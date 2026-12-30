using System.Globalization;
using Microsoft.Graph;
using Microsoft.Graph.Models;

namespace Ten99.Aria.Integration.Graph.Calendar;

/// <summary>
/// Microsoft Graph implementation of <see cref="ICalendarService"/>. Requires a pre-authenticated
/// GraphServiceClient (provided via DI from GraphClientFactory). Times are requested and returned in UTC.
/// </summary>
public class GraphCalendarService(GraphServiceClient graphClient) : ICalendarService
{
	private static readonly string[] EventSelect =
	[
		"id", "subject", "start", "end", "isAllDay", "location", "organizer", "attendees",
		"isOnlineMeeting", "onlineMeeting", "showAs", "isCancelled", "seriesMasterId", "type", "bodyPreview", "webLink",
	];

	public async Task<IReadOnlyList<CalendarEventInfo>> GetEventsAsync(
		string mailbox, DateTimeOffset start, DateTimeOffset end,
		string? calendarId = null, int maxResults = 50, CancellationToken ct = default)
	{
		string startIso = start.ToUniversalTime().ToString("o");
		string endIso = end.ToUniversalTime().ToString("o");

		// Users[].CalendarView and Users[].Calendars[].CalendarView are distinct generated builders, so the
		// call branches (same pattern as the email service's folder-vs-mailbox split).
		EventCollectionResponse? res;
		if (string.IsNullOrEmpty(calendarId))
		{
			res = await graphClient.Users[mailbox].CalendarView.GetAsync(rc =>
			{
				rc.QueryParameters.StartDateTime = startIso;
				rc.QueryParameters.EndDateTime = endIso;
				rc.QueryParameters.Top = maxResults;
				rc.QueryParameters.Select = EventSelect;
				rc.Headers.Add("Prefer", "outlook.timezone=\"UTC\"");
			}, ct);
		}
		else
		{
			res = await graphClient.Users[mailbox].Calendars[calendarId].CalendarView.GetAsync(rc =>
			{
				rc.QueryParameters.StartDateTime = startIso;
				rc.QueryParameters.EndDateTime = endIso;
				rc.QueryParameters.Top = maxResults;
				rc.QueryParameters.Select = EventSelect;
				rc.Headers.Add("Prefer", "outlook.timezone=\"UTC\"");
			}, ct);
		}

		return [.. (res?.Value ?? []).Select(MapEvent).OrderBy(e => e.Start)];
	}

	public async Task<IReadOnlyList<FreeBusyInfo>> GetFreeBusyAsync(
		string mailbox, IReadOnlyList<string> schedules, DateTimeOffset start, DateTimeOffset end,
		int intervalMinutes = 30, CancellationToken ct = default)
	{
		var body = new Microsoft.Graph.Users.Item.Calendar.GetSchedule.GetSchedulePostRequestBody
		{
			Schedules = [.. schedules],
			StartTime = new DateTimeTimeZone { DateTime = start.ToUniversalTime().ToString("o"), TimeZone = "UTC" },
			EndTime = new DateTimeTimeZone { DateTime = end.ToUniversalTime().ToString("o"), TimeZone = "UTC" },
			AvailabilityViewInterval = intervalMinutes,
		};

		var res = await graphClient.Users[mailbox].Calendar.GetSchedule.PostAsGetSchedulePostResponseAsync(body, cancellationToken: ct);
		return [.. (res?.Value ?? []).Select(MapSchedule)];
	}

	public async Task<MeetingTimeSuggestionsInfo> FindMeetingTimesAsync(
		string mailbox, IReadOnlyList<string> attendees, int durationMinutes,
		DateTimeOffset? windowStart = null, DateTimeOffset? windowEnd = null,
		int maxCandidates = 20, CancellationToken ct = default)
	{
		var body = new Microsoft.Graph.Users.Item.FindMeetingTimes.FindMeetingTimesPostRequestBody
		{
			Attendees = [.. attendees.Select(a => new AttendeeBase
			{
				EmailAddress = new EmailAddress { Address = a },
				Type = AttendeeType.Required,
			})],
			MeetingDuration = TimeSpan.FromMinutes(durationMinutes),
			MaxCandidates = maxCandidates,
			ReturnSuggestionReasons = true,
		};

		if (windowStart is not null && windowEnd is not null)
		{
			body.TimeConstraint = new TimeConstraint
			{
				TimeSlots =
				[
					new TimeSlot
					{
						Start = new DateTimeTimeZone { DateTime = windowStart.Value.ToUniversalTime().ToString("o"), TimeZone = "UTC" },
						End = new DateTimeTimeZone { DateTime = windowEnd.Value.ToUniversalTime().ToString("o"), TimeZone = "UTC" },
					},
				],
			};
		}

		var res = await graphClient.Users[mailbox].FindMeetingTimes.PostAsync(body, cancellationToken: ct);
		return new MeetingTimeSuggestionsInfo
		{
			EmptySuggestionsReason = res?.EmptySuggestionsReason,
			Suggestions = [.. (res?.MeetingTimeSuggestions ?? []).Select(MapSuggestion)],
		};
	}

	public async Task<WorkTimeInfo> GetWorkTimeAsync(string mailbox, CancellationToken ct = default)
	{
		var settings = await graphClient.Users[mailbox].MailboxSettings.GetAsync(cancellationToken: ct);
		return new WorkTimeInfo
		{
			Mailbox = mailbox,
			TimeZone = settings?.TimeZone,
			WorkingHours = MapWorkingHours(settings?.WorkingHours),
		};
	}

	// ---- mapping ----

	private static CalendarEventInfo MapEvent(Event e) => new()
	{
		Id = e.Id ?? "",
		Subject = e.Subject,
		Start = ParseDtz(e.Start),
		End = ParseDtz(e.End),
		TimeZone = e.Start?.TimeZone,
		IsAllDay = e.IsAllDay ?? false,
		Location = e.Location?.DisplayName,
		OrganizerName = e.Organizer?.EmailAddress?.Name,
		OrganizerAddress = e.Organizer?.EmailAddress?.Address,
		Attendees = e.Attendees?.Select(a => new EventAttendeeInfo
		{
			Name = a.EmailAddress?.Name,
			Address = a.EmailAddress?.Address,
			Type = a.Type?.ToString(),
			Response = a.Status?.Response?.ToString(),
		}).ToList(),
		IsOnlineMeeting = e.IsOnlineMeeting ?? false,
		OnlineMeetingJoinUrl = e.OnlineMeeting?.JoinUrl,
		ShowAs = e.ShowAs?.ToString(),
		IsCancelled = e.IsCancelled ?? false,
		IsRecurring = e.SeriesMasterId is not null
			|| e.Type is EventType.Occurrence or EventType.Exception or EventType.SeriesMaster,
		SeriesMasterId = e.SeriesMasterId,
		BodyPreview = e.BodyPreview,
		WebLink = e.WebLink,
	};

	private static FreeBusyInfo MapSchedule(ScheduleInformation s) => new()
	{
		ScheduleId = s.ScheduleId ?? "",
		AvailabilityView = s.AvailabilityView,
		Slots = s.ScheduleItems?.Select(i => new FreeBusySlot
		{
			Status = i.Status?.ToString(),
			Start = ParseDtz(i.Start),
			End = ParseDtz(i.End),
		}).ToList(),
		WorkingHours = MapWorkingHours(s.WorkingHours),
		Error = s.Error?.Message,
	};

	private static MeetingTimeSuggestionInfo MapSuggestion(MeetingTimeSuggestion s) => new()
	{
		ConfidencePercent = (int)Math.Round(s.Confidence ?? 0),
		Start = ParseDtz(s.MeetingTimeSlot?.Start),
		End = ParseDtz(s.MeetingTimeSlot?.End),
		TimeZone = s.MeetingTimeSlot?.Start?.TimeZone,
		Attendees = s.AttendeeAvailability?.Select(a => new AttendeeAvailabilityInfo
		{
			Address = a.Attendee?.EmailAddress?.Address,
			Availability = a.Availability?.ToString(),
		}).ToList(),
	};

	private static WorkingHoursInfo? MapWorkingHours(WorkingHours? wh)
	{
		if (wh is null) return null;
		return new WorkingHoursInfo
		{
			DaysOfWeek = wh.DaysOfWeek?.Select(d => d?.ToString() ?? "").Where(x => x.Length > 0).ToList(),
			StartTime = wh.StartTime?.ToString(),
			EndTime = wh.EndTime?.ToString(),
			TimeZone = wh.TimeZone?.Name,
		};
	}

	// Graph returns the local date/time string plus a time-zone name. With the Prefer: outlook.timezone="UTC"
	// header set on reads, the string is UTC; parse it as such.
	private static DateTimeOffset? ParseDtz(DateTimeTimeZone? dtz)
	{
		if (dtz?.DateTime is null) return null;
		return DateTimeOffset.TryParse(dtz.DateTime, CultureInfo.InvariantCulture,
			DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var dto)
			? dto
			: null;
	}
}
