namespace Ten99.Aria.Mcp.Codecks.Models;

/// <summary>
/// Request for the read-only vision-board tools (US 774). The list operation uses <see cref="AccountId"/>
/// (and optionally narrows to one board by its <see cref="AccountSeq"/> — the <c>/vision/N</c> number);
/// the get operation uses <see cref="BoardId"/> (the board UUID).
/// </summary>
internal class CodecksVisionBoardRequest
{
	/// <summary>Active account GUID; scopes the <c>account(&lt;id&gt;).visionBoards</c> list query.</summary>
	public string AccountId { get; set; } = string.Empty;

	/// <summary>Optional board <c>accountSeq</c> (the <c>/vision/N</c> number) to narrow the list to one board.</summary>
	public int? AccountSeq { get; set; }

	/// <summary>Board UUID for a single-board get.</summary>
	public string? BoardId { get; set; }
}
