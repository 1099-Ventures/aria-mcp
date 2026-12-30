namespace Ten99.Aria.Integration.Graph.Calendar;

/// <summary>Result of a find-meeting-times request: candidate slots, or a reason none were offered.</summary>
public record MeetingTimeSuggestionsInfo
{
	/// <summary>Set when no suggestions were returned (e.g. attendeesUnavailable, organizerUnavailable).
	/// Null on success.</summary>
	public string? EmptySuggestionsReason { get; init; }

	public IReadOnlyList<MeetingTimeSuggestionInfo> Suggestions { get; init; } = [];
}

public record MeetingTimeSuggestionInfo
{
	/// <summary>0-100 confidence that the slot works for the attendees.</summary>
	public int ConfidencePercent { get; init; }
	public DateTimeOffset? Start { get; init; }
	public DateTimeOffset? End { get; init; }
	public string? TimeZone { get; init; }
	public IReadOnlyList<AttendeeAvailabilityInfo>? Attendees { get; init; }
}

public record AttendeeAvailabilityInfo
{
	public string? Address { get; init; }

	/// <summary>free | tentative | busy | oof | workingElsewhere | unknown.</summary>
	public string? Availability { get; init; }
}
