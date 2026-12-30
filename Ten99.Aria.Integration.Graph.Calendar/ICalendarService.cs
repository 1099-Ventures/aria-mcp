namespace Ten99.Aria.Integration.Graph.Calendar;

/// <summary>
/// Stateless calendar operations via Microsoft Graph, provider-neutral by intent (the name carries
/// "Graph" for lineage, exactly like the email contract). The caller supplies the mailbox; the
/// GraphServiceClient is pre-authenticated via Integration.Graph. This is the READ surface (US 787);
/// RSVP and write members arrive in later stories (788, 789, 792).
/// </summary>
public interface ICalendarService
{
	/// <summary>Events overlapping [<paramref name="start"/>, <paramref name="end"/>) for the mailbox's
	/// calendar, recurrences expanded (Graph <c>calendarView</c>). Times are returned in UTC, ordered by
	/// start.</summary>
	Task<IReadOnlyList<CalendarEventInfo>> GetEventsAsync(
		string mailbox, DateTimeOffset start, DateTimeOffset end,
		string? calendarId = null, int maxResults = 50, CancellationToken ct = default);

	/// <summary>Free/busy for one or more <paramref name="schedules"/> (mailboxes/resources) over the window,
	/// via Graph <c>getSchedule</c>. Returns each schedule's availability view, slots, and working hours;
	/// per-schedule errors are carried on the item rather than thrown.</summary>
	Task<IReadOnlyList<FreeBusyInfo>> GetFreeBusyAsync(
		string mailbox, IReadOnlyList<string> schedules, DateTimeOffset start, DateTimeOffset end,
		int intervalMinutes = 30, CancellationToken ct = default);

	/// <summary>Candidate meeting times for a set of <paramref name="attendees"/>, via Graph
	/// <c>findMeetingTimes</c>. NOTE: delegated-only at Graph — under app-only auth this call is not
	/// supported and will error; an autonomous agent should fall back to <see cref="GetFreeBusyAsync"/>.</summary>
	Task<MeetingTimeSuggestionsInfo> FindMeetingTimesAsync(
		string mailbox, IReadOnlyList<string> attendees, int durationMinutes,
		DateTimeOffset? windowStart = null, DateTimeOffset? windowEnd = null,
		int maxCandidates = 20, CancellationToken ct = default);

	/// <summary>The mailbox's time zone and working hours, from Graph <c>mailboxSettings</c>
	/// (<c>MailboxSettings.Read</c>). Underpins multi-timezone scheduling.</summary>
	Task<WorkTimeInfo> GetWorkTimeAsync(string mailbox, CancellationToken ct = default);
}
