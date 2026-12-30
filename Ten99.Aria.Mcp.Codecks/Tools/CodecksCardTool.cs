using Microsoft.Extensions.Configuration;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Text.Json;
using Ten99.Aria.Mcp.Codecks.Models;
using Ten99.Aria.Mcp.Codecks.Operations;

namespace Ten99.Aria.Mcp.Codecks.Tools;

/// <summary>Card domain (<c>card_*</c>) — search, detail, list-by-deck, create, update (ADO #437).</summary>
[McpServerToolType]
public static class CodecksCardTool
{
	// The MCP owns the status rules so callers never hit a raw Codecks 500 for a bad value.
	// Codecks card workflow statuses; 'blocked' is NOT one (it's the derived hasBlockingDeps).
	private static readonly HashSet<string> ValidCardStatuses = new(StringComparer.OrdinalIgnoreCase)
	{
		"not_started", "started", "snoozing", "done"
	};

	private static CallToolResult ErrorResult(string message)
		=> new() { Content = [new TextContentBlock { Text = JsonSerializer.Serialize(new { success = false, error = message }) }] };

	[McpServerTool(Name = "card_search")]
	[Description("✅ TESTED & READY - Search cards across the Codecks workspace. RECOMMENDED: pass projectId to scope to the project you're working in (so you don't surface a card from an unrelated project). Optional deckId narrows further (deck > project > account-wide). accountId is OPTIONAL: when omitted and no projectId/deckId is given, the active account (resolved from the token) is used for an account-wide search. Optional filters: accountSeq (the human card number), titleContains (substring), status, assigneeId, docFilter ('all' default | 'exclude' for work cards only | 'only' for docs), derivedStatus (comma-separated include-filter over the real triage signal: assigned|unassigned|hero|archived|done|doc — e.g. 'assigned' for open+assigned), blocked ('all' default | 'only' for blocked | 'exclude' for unblocked — 'blocked' is the dependency state hasBlockingDeps, NOT a status or tag), tag (keep only cards carrying this tag value — a projectTag GUID from tag_list, a hero-card accountSeq as a string since hero cards act as tags/epics, or the literal 'default' for a deck's default tag). Returns a trimmed shape {cardId, accountSeq, displayId, title, deckId, status, derivedStatus, isDoc, hasBlockingDeps, tags, parentCard, visionBoard} and a top-level count - use card_get_detail for full card data. parentCard is the parent/hero card's UUID (null when the card has no parent) - a card with a parent is NOT unparented just because older responses omitted the field; resolve the UUID with card_get_detail for the parent's number/code. displayId is the Codecks UI code (e.g. $1i1) for the same card; pass it back to card_get_detail directly. visionBoard is null, or {id, accountSeq, state, url} when the card has an attached Vision Board (a visual canvas) - treat such a card as 'content lives on the board', NOT as under-scoped work, and use url to open it. Supports limit (default 30) and offset.")]
	public static async Task<CallToolResult> SearchCards(
		IConfiguration config,
		HttpClient httpClient,
		string? accountId = null,
		string? projectId = null,
		string? deckId = null,
		int? accountSeq = null,
		string? titleContains = null,
		string? status = null,
		string? assigneeId = null,
		string? docFilter = null,
		string? derivedStatus = null,
		string? blocked = null,
		string? tag = null,
		int offset = 0,
		int limit = 30)
	{
		// Scope is deck > project > account-wide. Only the account-wide branch needs an account id,
		// so resolve it from the token when the caller omits all three (card_get_detail does the same).
		if (string.IsNullOrWhiteSpace(accountId) && string.IsNullOrWhiteSpace(projectId) && string.IsNullOrWhiteSpace(deckId))
		{
			accountId = await CodecksCardResolver.ResolveAccountIdAsync(config, httpClient);
			if (string.IsNullOrEmpty(accountId))
				return ErrorResult("Could not resolve the active account for an account-wide search. Pass accountId, projectId, or deckId.");
		}

		var request = new CodecksSearchCardsRequest
		{
			AccountId = accountId ?? string.Empty,
			ProjectId = projectId,
			DeckId = deckId,
			AccountSeq = accountSeq,
			TitleContains = titleContains,
			Status = status,
			AssigneeId = assigneeId,
			DocFilter = docFilter,
			DerivedStatus = derivedStatus,
			Blocked = blocked,
			Tag = tag,
			Offset = offset,
			Limit = limit
		};

		return await new CodecksSearchCardsOperation(CodecksRateLimit.Limiter, ref CodecksRateLimit.LastReset).Execute(config, httpClient, request);
	}

	[McpServerTool(Name = "card_get_detail")]
	[Description("✅ TESTED & READY - Get comprehensive detailed information about a specific card. Accepts the card UUID, the human card number (accountSeq, e.g. 1141), OR the Codecks UI code / displayId (e.g. $1i1) - a card number or UI code is resolved to the UUID internally before loading (Codecks returns an opaque HTTP 500 if handed a card number directly). The leading $ marks a UI code; a bare number is the raw accountSeq. Returns card metadata (including displayId) with deck context, assignee/creator, parent card, milestone, tags, count fields, and the attached vision board. The card's visionBoard is the board's UUID (null when none); the board's metadata {accountSeq, state, url} is in the top-level visionBoard relation map (url is the /vision/N UI link). A card with a board holds its real content on that board - don't read a thin such card as under-scoped work.")]
	public static async Task<CallToolResult> GetCardDetail(IConfiguration config, HttpClient httpClient, string cardId, int offset = 0)
	{
		// A card can be named three ways: the UUID (used as-is), a bare accountSeq (the human card number),
		// or the UI code / displayId (e.g. $1i1). CodecksCardResolver turns the latter two into the UUID so
		// we never hand Codecks a bad id (it answers with an unhandled 500).
		(string? resolvedId, CallToolResult? error) = await CodecksCardResolver.ResolveAsync(config, httpClient, cardId);
		if (error is not null)
			return error;

		return await new CodecksGetCardDetailOperation(CodecksRateLimit.Limiter, ref CodecksRateLimit.LastReset).Execute(config, httpClient, new CodecksDetailRequest(resolvedId!, offset));
	}

	[McpServerTool(Name = "card_list_by_deck")]
	[Description("✅ TESTED & READY - List all cards within a specific deck with title + content + strategic count hints. Exception to trimmed payload strategy: returns card title and content for deck-focused card browsing, plus strategic count fields (count:comments, count:attachments, count:activities, count:childCards, count:blockedCards, count:blockingCards) to indicate available detail depth. Includes context relations (assignee, creator, deck) and uses chronological ordering with reasonable deck-size limits. Integrates with card_get_detail through count indicators for list → detail workflow. Returns {count, cards:[…], deck, …relation maps} — top-level count is 0 on empty.")]
	public static Task<CallToolResult> ListCardsByDeck(IConfiguration config, HttpClient httpClient, string deckId, int offset = 0)
		=> new CodecksListCardsByDeckOperation(CodecksRateLimit.Limiter, ref CodecksRateLimit.LastReset).Execute(config, httpClient, new CodecksDetailRequest(deckId, offset));

	[McpServerTool(Name = "card_create")]
	[Description("✅ TESTED & READY - Create a new card in a Codecks deck. REQUIRED: deckId (string) and content (string - supports Markdown formatting). OPTIONAL: effort (int - MUST be Fibonacci number: 0,1,2,3,5,8,13,21... warns if >8), priority (string - MUST be 'a' (high), 'b' (medium), or 'c' (low)), assigneeId (string - user GUID, use user_list to lookup), dueDate (string - ISO 8601 format, e.g., '2024-12-31T23:59:59Z'), subscribeCreator (bool), putInQueue (bool), addAsBookmark (bool), isDoc (bool), masterTags (string array of projectTag ids from tag_list — sets the card's tags), milestoneId (string — assign to a milestone), sprintId (string — assign to a run/sprint), parentId (a parent/hero card to create this card under — a UUID, the accountSeq number, or the $displayId; the parent is validated BEFORE the card is created, so a bad parent fails without creating an orphan). When referencing another card in content, write its displayId as $2vk (1446) with no backticks so Codecks links it; never write $ before a raw accountSeq ($1446) or a # ref. Returns the created card details with validation warnings if applicable; when parentId was given, the result also carries parentCard + parented:true, or parentWarning if the card was created but could not be parented.")]
	public static async Task<CallToolResult> CreateCard(
		IConfiguration config,
		HttpClient httpClient,
		string deckId,
		string content,
		int? effort = null,
		string? priority = null,
		string? assigneeId = null,
		string? dueDate = null,
		bool? subscribeCreator = null,
		bool? putInQueue = null,
		bool? addAsBookmark = null,
		bool? isDoc = null,
		string[]? masterTags = null,
		string? milestoneId = null,
		string? sprintId = null,
		string? parentId = null)
	{
		// US 779: resolve/validate the parent BEFORE creating, so a bad or unreadable parent fails fast
		// without leaving an orphaned card behind. Resolving also normalises accountSeq/$code → UUID.
		string? parentUuid = null;
		if (!string.IsNullOrWhiteSpace(parentId))
		{
			(string? resolvedParent, CallToolResult? parentError) = await CodecksCardResolver.ResolveAsync(config, httpClient, parentId);
			if (parentError is not null)
				return parentError;
			parentUuid = resolvedParent;
		}

		var request = new CodecksCreateCardRequest
		{
			DeckId = deckId,
			Content = content,
			Effort = effort,
			Priority = priority,
			AssigneeId = assigneeId,
			DueDate = dueDate,
			SubscribeCreator = subscribeCreator,
			PutInQueue = putInQueue,
			AddAsBookmark = addAsBookmark,
			IsDoc = isDoc,
			MasterTags = masterTags,
			MilestoneId = milestoneId,
			SprintId = sprintId
		};

		CallToolResult createResult = await new CodecksCreateCardOperation(CodecksRateLimit.Limiter, ref CodecksRateLimit.LastReset)
			.Execute(config, httpClient, request);

		// No parent requested — return the create result verbatim.
		if (parentUuid is null)
			return createResult;

		// US 779: parent requested. Pull the new card's id (payload.id) and attach it under the parent via the
		// proven childCards path. A missing id means the create itself failed — surface that as-is (nothing to parent).
		string? newCardId = CreatedCardId(createResult);
		if (newCardId is null)
			return createResult;

		CallToolResult attachResult = await new CodecksChildCardsOperation(CodecksRateLimit.Limiter, ref CodecksRateLimit.LastReset)
			.ExecuteAsync(config, httpClient, CodecksChildCardsOperation.Mode.Add, parentUuid, [newCardId]);

		return MergeParentOutcome(createResult, attachResult, parentUuid);
	}

	// The dispatch/cards/create response is {payload:{id,accountSeq,displayId}, actionId}. Pull payload.id.
	private static string? CreatedCardId(CallToolResult createResult)
	{
		try
		{
			string? text = (createResult.Content.FirstOrDefault() as TextContentBlock)?.Text;
			if (string.IsNullOrEmpty(text)) return null;
			using JsonDocument doc = JsonDocument.Parse(text);
			return doc.RootElement.TryGetProperty("payload", out JsonElement p)
				&& p.TryGetProperty("id", out JsonElement id) && id.ValueKind == JsonValueKind.String
				? id.GetString() : null;
		}
		catch (JsonException) { return null; }
	}

	// Re-emit the created-card payload annotated with the parenting outcome. A failed attach is a WARNING,
	// not an error: the card exists and is recoverable with card_add_child, so we never hide that it was created.
	private static CallToolResult MergeParentOutcome(CallToolResult createResult, CallToolResult attachResult, string parentUuid)
	{
		bool attached = false;
		string? attachError = null;
		try
		{
			string? attachText = (attachResult.Content.FirstOrDefault() as TextContentBlock)?.Text;
			if (!string.IsNullOrEmpty(attachText))
			{
				using JsonDocument ad = JsonDocument.Parse(attachText);
				JsonElement ar = ad.RootElement;
				attached = ar.TryGetProperty("success", out JsonElement s) && s.ValueKind == JsonValueKind.True;
				if (!attached && ar.TryGetProperty("error", out JsonElement er) && er.ValueKind == JsonValueKind.String)
					attachError = er.GetString();
			}
		}
		catch (JsonException) { }

		Dictionary<string, object?> merged = new();
		try
		{
			string? createText = (createResult.Content.FirstOrDefault() as TextContentBlock)?.Text;
			if (!string.IsNullOrEmpty(createText))
			{
				using JsonDocument cd = JsonDocument.Parse(createText);
				foreach (JsonProperty prop in cd.RootElement.EnumerateObject())
					merged[prop.Name] = prop.Value.Clone();
			}
		}
		catch (JsonException) { }

		merged["parentCard"] = parentUuid;
		merged["parented"] = attached;
		if (!attached)
			merged["parentWarning"] = $"Card created, but could not be parented under {parentUuid}" +
				(attachError is null ? "." : $": {attachError}") +
				" The card exists — attach it with card_add_child.";

		return new CallToolResult { Content = [new TextContentBlock { Text = JsonSerializer.Serialize(merged) }] };
	}

	[McpServerTool(Name = "card_update")]
	[Description("✅ TESTED & READY - Update an existing card in Codecks. REQUIRED: cardId - the card UUID, the human card number (accountSeq, e.g. 1141), OR the Codecks UI code / displayId (e.g. $1i1); a number or UI code is resolved to the UUID internally (the leading $ marks a UI code, a bare number is the raw accountSeq). OPTIONAL: title (string), content (string - supports Markdown), effort (int - MUST be Fibonacci number: 0,1,2,3,5,8,13,21... warns if >8), priority (string - MUST be 'a' (high), 'b' (medium), or 'c' (low)), assigneeId (string - user GUID), dueDate (string - ISO 8601 format), deckId (string - move to different deck), milestoneId (string), sprintId (string), visibility (string - 'normal' or 'archived' for soft delete), status (string), masterTags (string array of projectTag ids from tag_list — replaces the card's tags), isDoc (bool — true converts the card to a Doc (status-less reference material), false converts it back to a work card), clearSprint (bool — true removes the card from its run/sprint; this is the only way to clear the run, since sprintId can only move a card to a different run, not unset it; don't pass sprintId and clearSprint together), clearMilestone (bool — true removes the card's milestone), clearDueDate (bool — true clears the card's due date), clearAssignee (bool — true unassigns the card). The three clear* siblings work like clearSprint: each is the only way to unset that field (passing an empty milestoneId/dueDate/assigneeId just leaves it unchanged), and each is mutually exclusive with its set counterpart (don't pass milestoneId and clearMilestone together, etc.). All fields except cardId are optional - only provide the fields you want to update. When referencing another card in content, write its displayId as $2vk (1446) with no backticks so Codecks links it; never write $ before a raw accountSeq ($1446) or a # ref. Returns updated card confirmation with validation warnings if applicable.")]
	public static async Task<CallToolResult> UpdateCard(
		IConfiguration config,
		HttpClient httpClient,
		string cardId,
		string? title = null,
		string? content = null,
		int? effort = null,
		string? priority = null,
		string? assigneeId = null,
		string? dueDate = null,
		string? deckId = null,
		string? milestoneId = null,
		string? sprintId = null,
		string? visibility = null,
		string? status = null,
		string[]? masterTags = null,
		bool? isDoc = null,
		bool? clearSprint = null,
		bool? clearMilestone = null,
		bool? clearDueDate = null,
		bool? clearAssignee = null)
	{
		// Purely client-side guard: reject an invalid status before any API call (no opaque 500).
		if (!string.IsNullOrWhiteSpace(status) && !ValidCardStatuses.Contains(status.Trim()))
			return ErrorResult(
				$"Invalid status '{status}'. Codecks card status must be one of: not_started, started, snoozing, done. " +
				"('blocked' is a derived property (hasBlockingDeps), not a settable status.)");

		// Accept a UUID, card number, or UI code; the mutation needs the UUID.
		(string? resolvedId, CallToolResult? error) = await CodecksCardResolver.ResolveAsync(config, httpClient, cardId);
		if (error is not null)
			return error;

		var request = new CodecksUpdateCardRequest
		{
			CardId = resolvedId!,
			Title = title,
			Content = content,
			Effort = effort,
			Priority = priority,
			AssigneeId = assigneeId,
			DueDate = dueDate,
			DeckId = deckId,
			MilestoneId = milestoneId,
			SprintId = sprintId,
			Visibility = visibility,
			Status = status,
			MasterTags = masterTags,
			IsDoc = isDoc,
			ClearSprint = clearSprint,
			ClearMilestone = clearMilestone,
			ClearDueDate = clearDueDate,
			ClearAssignee = clearAssignee
		};

		return await new CodecksUpdateCardOperation(CodecksRateLimit.Limiter, ref CodecksRateLimit.LastReset).Execute(config, httpClient, request);
	}

	[McpServerTool(Name = "card_delete")]
	[Description("Delete a card from Codecks - removes it from the UI (visibility 'deleted'). REQUIRED: cardId - the card UUID, the human card number (accountSeq, e.g. 1141), OR the Codecks UI code / displayId (e.g. $1i1). This is a deeper soft delete than card_update's visibility 'archived': the card disappears from normal views and is harder to find than an archived card, but it is NOT permanently purged - it remains retrievable by id. Use card_update with visibility 'archived' if you only want a visible, browsable archive. OPTIONAL: deleteFiles (bool, default false) - also purge the card's attached files. Requires a producer-tier (or higher) token.")]
	public static async Task<CallToolResult> DeleteCard(IConfiguration config, HttpClient httpClient, string cardId, bool deleteFiles = false)
	{
		// Accept a UUID, card number, or UI code; the delete needs the UUID.
		(string? resolvedId, CallToolResult? error) = await CodecksCardResolver.ResolveAsync(config, httpClient, cardId);
		if (error is not null)
			return error;

		return await new CodecksDeleteCardOperation(CodecksRateLimit.Limiter, ref CodecksRateLimit.LastReset)
			.Execute(config, httpClient, new CodecksDeleteCardRequest { CardId = resolvedId!, DeleteFiles = deleteFiles });
	}
}
