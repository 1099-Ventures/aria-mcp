using System.ComponentModel;
using Ten99.Aria.Mcp.Codecks.Models;

namespace Ten99.Aria.Mcp.Codecks.Operations;

/// <summary>
/// Removes a card from the UI via <c>dispatch/cards/bulkUpdate</c> with <c>visibility: "deleted"</c>. This
/// is a deeper soft delete than <c>card_update</c>'s <c>visibility: "archived"</c>: the card disappears from
/// normal views and is harder to find than an archived card, but it is not purged — it remains retrievable
/// by id. Producer-tier action. The UI also sends a <c>sessionId</c>, but it is not required for token auth
/// (same as deck delete). <c>deleteFiles</c> controls whether the card's attachments are purged too.
/// </summary>
[Description("Delete a Codecks card")]
internal class CodecksDeleteCardOperation(SemaphoreSlim rateLimiter, ref DateTime lastReset)
	: CodecksOperationBaseExtended<CodecksDeleteCardOperation, CodecksDeleteCardRequest>(rateLimiter, ref lastReset)
{
	protected override string Endpoint => "dispatch/cards/bulkUpdate";

	protected override object BuildRequest(CodecksDeleteCardRequest request)
	{
		if (string.IsNullOrWhiteSpace(request.CardId))
			throw new ArgumentException("cardId is required to delete a card.");

		return new Dictionary<string, object?>
		{
			["ids"] = new[] { request.CardId },
			["visibility"] = "deleted",
			["deleteFiles"] = request.DeleteFiles,
		};
	}
}
