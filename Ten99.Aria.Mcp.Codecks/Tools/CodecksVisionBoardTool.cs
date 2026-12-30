using Microsoft.Extensions.Configuration;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Text.Json;
using Ten99.Aria.Mcp.Codecks.Models;
using Ten99.Aria.Mcp.Codecks.Operations;

namespace Ten99.Aria.Mcp.Codecks.Tools;

/// <summary>
/// Vision-board domain (<c>vision_board_*</c>, US 774). A Vision Board is a visual canvas (UI flows, game
/// loops, narrative/quest maps, reference/art boards) attached 1:1 to a card. These read-only tools surface
/// board METADATA and the UI link so an agent knows a card's substance lives on a board (rather than
/// mis-triaging a thin card as under-scoped). The board's canvas CONTENTS are NOT available: they live on a
/// separate realtime <c>wss://…/room/vision-board/&lt;id&gt;</c> channel (binary, cookie auth) the API token
/// cannot reach — tracked as backlog US 775.
/// </summary>
[McpServerToolType]
public static class CodecksVisionBoardTool
{
	[McpServerTool(Name = "vision_board_list")]
	[Description("List the vision boards in the active Codecks workspace (the data behind the UI's board picker). Returns {count, boards:[{id, accountSeq, state, url, card}]} where url is the UI link (https://<workspace>.codecks.io/vision/<accountSeq>) and card is the attached card's UUID — look it up in the returned 'card' relation map for its title/displayId. 'state' is the board's lock state (default | readOnly | locked). Read-only; board CONTENTS (canvas nodes) are not returned (see vision_board_get notes).")]
	public static async Task<CallToolResult> ListVisionBoards(IConfiguration config, HttpClient httpClient)
	{
		string? accountId = await CodecksCardResolver.ResolveAccountIdAsync(config, httpClient);
		if (string.IsNullOrEmpty(accountId))
			return ErrorResult("Could not resolve the active account to list vision boards.");

		return await new CodecksListVisionBoardsOperation(CodecksRateLimit.Limiter, ref CodecksRateLimit.LastReset)
			.Execute(config, httpClient, new CodecksVisionBoardRequest { AccountId = accountId });
	}

	[McpServerTool(Name = "vision_board_get")]
	[Description("Get a single vision board's metadata. REQUIRED: boardId — the board UUID, the board number (accountSeq, e.g. 1), or a /vision/N link (e.g. https://acme.codecks.io/vision/1); a number or link is resolved to the UUID internally. Returns the board {id, accountSeq, state, url} and its attached card (normalized maps, like card_get_detail). NOTE: this returns metadata only. The board's actual canvas contents (text/card/smart/image nodes) are served over a separate realtime websocket channel that this API token cannot reach, so they are NOT available here — use the url to open the board in the Codecks UI.")]
	public static async Task<CallToolResult> GetVisionBoard(IConfiguration config, HttpClient httpClient, string boardId)
	{
		(string? uuid, CallToolResult? error) = await CodecksVisionBoardResolver.ResolveAsync(config, httpClient, boardId);
		if (error is not null)
			return error;

		return await new CodecksGetVisionBoardOperation(CodecksRateLimit.Limiter, ref CodecksRateLimit.LastReset)
			.Execute(config, httpClient, new CodecksVisionBoardRequest { BoardId = uuid! });
	}

	private static CallToolResult ErrorResult(string message)
		=> new() { Content = [new TextContentBlock { Text = JsonSerializer.Serialize(new { success = false, error = message }) }] };
}
