using Microsoft.Extensions.Configuration;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System.ComponentModel;
using Ten99.Aria.Mcp.Codecks.Models;
using Ten99.Aria.Mcp.Codecks.Operations;

namespace Ten99.Aria.Mcp.Codecks.Tools;

/// <summary>
/// Hand-queue domain (<c>card_*_hand</c>). A user's "hand" is the set of cards drawn for them to work on.
/// The organisation API token addresses a specific user's hand by <c>userId</c> (from <c>user_list</c>),
/// so these can manage any user's hand, not just the token owner's.
/// </summary>
[McpServerToolType]
public static class CodecksHandTool
{
	[McpServerTool(Name = "card_add_to_hand")]
	[Description("Add one or more cards to a user's hand (the hand queue — the cards drawn for that user to work on). REQUIRED: userId (the target user's GUID, from user_list — this is whose hand the cards go to), cardIds (one or more cards; each may be a card UUID, the card number (accountSeq), or the UI code like $2ws). Requires a producer-tier (or higher) token.")]
	public static Task<CallToolResult> AddToHand(IConfiguration config, HttpClient httpClient, string userId, string[] cardIds)
		=> RunAsync(config, httpClient, CodecksHandQueueOperation.Mode.Add, userId, cardIds);

	[McpServerTool(Name = "card_remove_from_hand")]
	[Description("Remove one or more cards from a user's hand (the hand queue). REQUIRED: userId (the target user's GUID, from user_list — whose hand to remove from), cardIds (one or more cards; each may be a card UUID, the card number (accountSeq), or the UI code like $2ws). Requires a producer-tier (or higher) token.")]
	public static Task<CallToolResult> RemoveFromHand(IConfiguration config, HttpClient httpClient, string userId, string[] cardIds)
		=> RunAsync(config, httpClient, CodecksHandQueueOperation.Mode.Remove, userId, cardIds);

	[McpServerTool(Name = "card_list_hand")]
	[Description("List the cards currently in a user's hand (the hand queue — the cards drawn for that user to work on now), in hand order. REQUIRED: userId (the target user's GUID, from user_list — whose hand to read; the organisation token can read any user's hand). Returns {count, hand:[{sortIndex, card}]} ordered by sortIndex; each card is the trimmed card shape (displayId, accountSeq, title, derivedStatus, tags, parentCard, vision board, …; parentCard is the parent/hero card's UUID, null when none). A hand entry whose card is in a project the token cannot read comes back as {sortIndex, card:null}, so the count still reflects the true hand size.")]
	public static async Task<CallToolResult> ListHand(IConfiguration config, HttpClient httpClient, string userId)
	{
		if (string.IsNullOrWhiteSpace(userId))
			return ErrorResult("userId is required (whose hand — a user GUID from user_list).");

		string? accountId = await CodecksCardResolver.ResolveAccountIdAsync(config, httpClient);
		if (string.IsNullOrEmpty(accountId))
			return ErrorResult("Could not resolve the active account to read the hand.");

		return await new CodecksListHandOperation(CodecksRateLimit.Limiter, ref CodecksRateLimit.LastReset)
			.Execute(config, httpClient, new CodecksHandListRequest { AccountId = accountId, UserId = userId });
	}

	static async Task<CallToolResult> RunAsync(IConfiguration config, HttpClient httpClient, CodecksHandQueueOperation.Mode mode, string userId, string[] cardIds)
	{
		if (string.IsNullOrWhiteSpace(userId))
			return ErrorResult("userId is required (whose hand — a user GUID from user_list).");
		if (cardIds is null || cardIds.Length == 0)
			return ErrorResult("At least one card id is required.");

		// Resolve every card id (UUID / accountSeq number / $displayId) to a UUID, failing on the first bad one.
		List<string> resolved = [];
		foreach (string cardId in cardIds)
		{
			(string? id, CallToolResult? error) = await CodecksCardResolver.ResolveAsync(config, httpClient, cardId);
			if (error is not null)
				return error;
			resolved.Add(id!);
		}

		return await new CodecksHandQueueOperation(CodecksRateLimit.Limiter, ref CodecksRateLimit.LastReset, mode)
			.Execute(config, httpClient, new CodecksHandQueueRequest { UserId = userId, CardIds = [.. resolved] });
	}

	private static CallToolResult ErrorResult(string message)
		=> new() { Content = [new TextContentBlock { Text = System.Text.Json.JsonSerializer.Serialize(new { success = false, error = message }) }] };
}
