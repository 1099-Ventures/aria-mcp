namespace Ten99.Aria.Mcp.Codecks.Models;

/// <summary>
/// Request for the read-only hand tool (US 776). A user's hand is read from
/// <c>account(&lt;id&gt;).queueEntries({cardDoneAt:null, userId})</c> — the active (not-yet-done) queue
/// entries, ordered by <c>sortIndex</c>. <see cref="AccountId"/> scopes the query; <see cref="UserId"/>
/// names whose hand to read (the organisation token can read any user's hand).
/// </summary>
internal class CodecksHandListRequest
{
	/// <summary>Active account GUID; scopes the <c>account(&lt;id&gt;).queueEntries</c> query.</summary>
	public string AccountId { get; set; } = string.Empty;

	/// <summary>The user whose hand to read (a user GUID from <c>user_list</c>).</summary>
	public string UserId { get; set; } = string.Empty;
}
