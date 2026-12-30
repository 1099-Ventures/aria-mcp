namespace Ten99.Aria.Integration.Graph.Calendar;

/// <summary>Free/busy for one schedule (mailbox or resource) over the requested window.</summary>
public record FreeBusyInfo
{
	public required string ScheduleId { get; init; }

	/// <summary>One digit per interval: 0 free, 1 tentative, 2 busy, 3 oof, 4 workingElsewhere.</summary>
	public string? AvailabilityView { get; init; }

	public IReadOnlyList<FreeBusySlot>? Slots { get; init; }
	public WorkingHoursInfo? WorkingHours { get; init; }

	/// <summary>Set when Graph returned a per-schedule error (e.g. no free/busy visibility). Null on success.</summary>
	public string? Error { get; init; }
}

public record FreeBusySlot
{
	/// <summary>free | tentative | busy | oof | workingElsewhere | unknown.</summary>
	public string? Status { get; init; }
	public DateTimeOffset? Start { get; init; }
	public DateTimeOffset? End { get; init; }
}

/// <summary>Working hours and time zone for a mailbox, from free/busy or mailbox settings.</summary>
public record WorkingHoursInfo
{
	public IReadOnlyList<string>? DaysOfWeek { get; init; }
	public string? StartTime { get; init; }
	public string? EndTime { get; init; }
	public string? TimeZone { get; init; }
}
