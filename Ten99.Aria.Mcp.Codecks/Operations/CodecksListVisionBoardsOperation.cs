using ModelContextProtocol.Protocol;
using Ten99.Aria.Mcp.Codecks.Models;

namespace Ten99.Aria.Mcp.Codecks.Operations;

/// <summary>
/// Lists the vision boards in a workspace via <c>account(&lt;id&gt;).visionBoards</c> (US 774) — the data
/// behind the UI's board picker. Each board carries <c>{ id, accountSeq, state }</c> plus its attached
/// <c>card</c> (the 1:1 owner). The base injector stamps the <c>/vision/N</c> url onto each board and the
/// <c>displayId</c> onto each card. With <see cref="CodecksVisionBoardRequest.AccountSeq"/> set, the list
/// is narrowed to the single board with that number (used to resolve a <c>/vision/N</c> to a UUID).
/// </summary>
internal class CodecksListVisionBoardsOperation(SemaphoreSlim rateLimiter, ref DateTime lastReset)
	: CodecksOperationBaseExtended<CodecksListVisionBoardsOperation, CodecksVisionBoardRequest>(rateLimiter, ref lastReset)
{
	protected override object BuildRequest(CodecksVisionBoardRequest request)
	{
		// Dictionary keys are written verbatim ($order/$first/accountSeq survive the camelCase policy),
		// same as the card search filter.
		Dictionary<string, object> filter = new() { ["$order"] = new[] { "accountSeq" } };
		if (request.AccountSeq is int seq)
		{
			filter["accountSeq"] = seq;
			filter["$first"] = true;
		}

		Dictionary<object, object> boardsLevel = new()
		{
			[new CodecksFilterKey("visionBoards", filter)] = new object[]
			{
				"id", "accountSeq", "state",
				new { card = new string[] { "cardId", "title", "accountSeq" } },
			},
		};

		return new
		{
			query = new Dictionary<string, object>
			{
				[$"account({request.AccountId})"] = new object[] { boardsLevel },
			},
		};
	}

	// Flatten the visionBoard map to {count, boards[]}, keeping the card + account relation maps for id
	// resolution — consistent with every other trimmed list tool.
	protected override CallToolResult FormatResponse(string response)
		=> FormatListResponse(response, "visionBoard", "boards");
}
