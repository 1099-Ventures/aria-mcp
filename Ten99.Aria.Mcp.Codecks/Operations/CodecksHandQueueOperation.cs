using System.ComponentModel;
using Ten99.Aria.Mcp.Codecks.Models;

namespace Ten99.Aria.Mcp.Codecks.Operations;

/// <summary>
/// Adds cards to, or removes cards from, a specific user's hand (the hand queue) via
/// <c>dispatch/handQueue/addCardsToHand</c> / <c>dispatch/handQueue/removeCards</c>. Both take the same
/// <c>{ userId, cardIds }</c> payload and differ only by endpoint. Because the token is an organisation API
/// token (not a user token), the target hand is named explicitly by <c>userId</c>. The UI also sends a
/// <c>sessionId</c>, but it is not required for token auth (same as the other dispatch ops).
/// </summary>
[Description("Add or remove cards on a user's hand")]
internal class CodecksHandQueueOperation(SemaphoreSlim rateLimiter, ref DateTime lastReset, CodecksHandQueueOperation.Mode mode)
	: CodecksOperationBaseExtended<CodecksHandQueueOperation, CodecksHandQueueRequest>(rateLimiter, ref lastReset)
{
	internal enum Mode { Add, Remove }

	private readonly Mode _mode = mode;

	protected override string Endpoint => _mode == Mode.Add
		? "dispatch/handQueue/addCardsToHand"
		: "dispatch/handQueue/removeCards";

	protected override object BuildRequest(CodecksHandQueueRequest request)
	{
		if (string.IsNullOrWhiteSpace(request.UserId))
			throw new ArgumentException("userId is required (whose hand to change).");
		if (request.CardIds is null || request.CardIds.Length == 0)
			throw new ArgumentException("at least one card id is required.");

		return new Dictionary<string, object?>
		{
			["userId"] = request.UserId,
			["cardIds"] = request.CardIds,
		};
	}
}
