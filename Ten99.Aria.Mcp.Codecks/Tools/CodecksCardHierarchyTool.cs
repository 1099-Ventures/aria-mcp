using Microsoft.Extensions.Configuration;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System.ComponentModel;
using Ten99.Aria.Mcp.Codecks.Operations;

namespace Ten99.Aria.Mcp.Codecks.Tools;

/// <summary>
/// Card hierarchy domain (<c>card_add_child</c> / <c>card_remove_child</c>). Parenting is parent-centric in
/// Codecks: the parent (hero) card carries a <c>childCards</c> list. Attaching a card to a hero sets this
/// relation. A single call read-modify-writes the parent's list so existing children are preserved.
/// </summary>
[McpServerToolType]
public static class CodecksCardHierarchyTool
{
	[McpServerTool(Name = "card_add_child")]
	[Description("Attach one or more child cards under a parent (hero) card - the Codecks parenting relation. REQUIRED: parentId (the hero/parent card), childIds (one or more child cards). Each id may be a card UUID, the card number (accountSeq), or the UI code like $2ws. Read-modify-writes the parent's childCards so existing children are kept; attaching an already-attached child is a no-op. Requires a producer-tier (or higher) token.")]
	public static async Task<CallToolResult> AddChild(IConfiguration config, HttpClient httpClient, string parentId, string[] childIds)
	{
		(string? parent, List<string>? children, CallToolResult? error) = await ResolveAsync(config, httpClient, parentId, childIds);
		if (error is not null)
			return error;
		return await new CodecksChildCardsOperation(CodecksRateLimit.Limiter, ref CodecksRateLimit.LastReset)
			.ExecuteAsync(config, httpClient, CodecksChildCardsOperation.Mode.Add, parent!, children!);
	}

	[McpServerTool(Name = "card_remove_child")]
	[Description("Detach one or more child cards from a parent (hero) card. REQUIRED: parentId (the hero/parent card), childIds (one or more child cards). Each id may be a card UUID, the card number (accountSeq), or the UI code like $2ws. Read-modify-writes the parent's childCards so the other children are kept; removing a card that isn't attached is a no-op. Requires a producer-tier (or higher) token.")]
	public static async Task<CallToolResult> RemoveChild(IConfiguration config, HttpClient httpClient, string parentId, string[] childIds)
	{
		(string? parent, List<string>? children, CallToolResult? error) = await ResolveAsync(config, httpClient, parentId, childIds);
		if (error is not null)
			return error;
		return await new CodecksChildCardsOperation(CodecksRateLimit.Limiter, ref CodecksRateLimit.LastReset)
			.ExecuteAsync(config, httpClient, CodecksChildCardsOperation.Mode.Remove, parent!, children!);
	}

	// Resolve the parent and every child to a UUID, failing on the first bad id.
	static async Task<(string? Parent, List<string>? Children, CallToolResult? Error)> ResolveAsync(
		IConfiguration config, HttpClient httpClient, string parentId, string[] childIds)
	{
		(string? parent, CallToolResult? parentError) = await CodecksCardResolver.ResolveAsync(config, httpClient, parentId);
		if (parentError is not null)
			return (null, null, parentError);

		if (childIds is null || childIds.Length == 0)
			return (null, null, ErrorResult("At least one child card id is required."));

		List<string> children = [];
		foreach (string childId in childIds)
		{
			(string? child, CallToolResult? childError) = await CodecksCardResolver.ResolveAsync(config, httpClient, childId);
			if (childError is not null)
				return (null, null, childError);
			children.Add(child!);
		}
		return (parent, children, null);
	}

	private static CallToolResult ErrorResult(string message)
		=> new() { Content = [new TextContentBlock { Text = System.Text.Json.JsonSerializer.Serialize(new { success = false, error = message }) }] };
}
