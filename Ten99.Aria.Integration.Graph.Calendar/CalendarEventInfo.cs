namespace Ten99.Aria.Integration.Graph.Calendar;

/// <summary>
/// A calendar event, provider-neutral. Times are returned in UTC (the service requests UTC rendering);
/// <see cref="TimeZone"/> carries the event's original start time zone for display.
/// </summary>
public record CalendarEventInfo
{
	public required string Id { get; init; }
	public string? Subject { get; init; }
	public DateTimeOffset? Start { get; init; }
	public DateTimeOffset? End { get; init; }

	/// <summary>The event's original start time zone (e.g. "Pacific Standard Time"); the times above are UTC.</summary>
	public string? TimeZone { get; init; }

	public bool IsAllDay { get; init; }
	public string? Location { get; init; }
	public string? OrganizerName { get; init; }
	public string? OrganizerAddress { get; init; }
	public IReadOnlyList<EventAttendeeInfo>? Attendees { get; init; }
	public bool IsOnlineMeeting { get; init; }
	public string? OnlineMeetingJoinUrl { get; init; }

	/// <summary>free | tentative | busy | oof | workingElsewhere | unknown.</summary>
	public string? ShowAs { get; init; }

	public bool IsCancelled { get; init; }
	public bool IsRecurring { get; init; }
	public string? SeriesMasterId { get; init; }
	public string? BodyPreview { get; init; }
	public string? WebLink { get; init; }
}

/// <summary>An event attendee and their response.</summary>
public record EventAttendeeInfo
{
	public string? Name { get; init; }
	public string? Address { get; init; }

	/// <summary>required | optional | resource.</summary>
	public string? Type { get; init; }

	/// <summary>none | organizer | tentativelyAccepted | accepted | declined | notResponded.</summary>
	public string? Response { get; init; }
}
