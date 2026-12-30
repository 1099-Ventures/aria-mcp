namespace Ten99.Aria.Integration.Graph.Calendar;

/// <summary>
/// A mailbox's working-time context: time zone and working hours, from Graph mailbox settings.
/// Work location (the per-day office/remote feature) is a delegated-only Graph capability and is not
/// read here; see the Calendar MCP README and the wiki app-only permissions guide.
/// </summary>
public record WorkTimeInfo
{
	public required string Mailbox { get; init; }
	public string? TimeZone { get; init; }
	public WorkingHoursInfo? WorkingHours { get; init; }
}
