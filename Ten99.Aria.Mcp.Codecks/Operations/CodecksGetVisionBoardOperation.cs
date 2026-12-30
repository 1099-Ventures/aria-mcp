using Ten99.Aria.Mcp.Codecks.Models;

namespace Ten99.Aria.Mcp.Codecks.Operations;

/// <summary>
/// Gets a single vision board by UUID via <c>visionBoard(&lt;uuid&gt;)</c> (US 774), returning its
/// <c>{ id, accountSeq, state }</c> and attached <c>card</c>. Returns the normalized maps (like
/// <c>card_get_detail</c>): the base injector stamps the <c>/vision/N</c> url onto the board and the
/// <c>displayId</c> onto the card. Board CONTENTS (canvas nodes) are not available here — they are served
/// over the separate realtime <c>wss://…/room/vision-board/&lt;id&gt;</c> channel (backlog, US 775).
/// </summary>
internal class CodecksGetVisionBoardOperation(SemaphoreSlim rateLimiter, ref DateTime lastReset)
	: CodecksOperationBaseExtended<CodecksGetVisionBoardOperation, CodecksVisionBoardRequest>(rateLimiter, ref lastReset)
{
	protected override object BuildRequest(CodecksVisionBoardRequest request)
	{
		return new
		{
			query = new Dictionary<string, object>
			{
				[$"visionBoard({request.BoardId})"] = new object[]
				{
					"id", "accountSeq", "state",
					new { card = new string[] { "cardId", "title", "accountSeq" } },
				},
			},
		};
	}
}
