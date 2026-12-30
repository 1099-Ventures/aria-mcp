using ModelContextProtocol.Protocol;
using System.Text.Json;
using Ten99.Aria.Mcp.Codecks.Models;

namespace Ten99.Aria.Mcp.Codecks.Operations;

internal class CodecksSearchCardsOperation(SemaphoreSlim rateLimiter, ref DateTime lastReset)
	: CodecksOperationBaseExtended<CodecksSearchCardsOperation, CodecksSearchCardsRequest>(rateLimiter, ref lastReset)
{
	// Trimmed, caller-relevant card shape — the single source of truth lives in CodecksTrimmedCard (US 779),
	// shared with card_list_hand so the two can't drift. Carries derivedStatus + isDoc (the "what kind of card
	// is this" triage signals), the vision board relation (US 774), and the parent (hero) FK (US 779).
	private static readonly object[] CardFields = CodecksTrimmedCard.Fields;

	// Captured from the request so FormatResponse can apply the doc filter client-side (safe — no risk
	// of a Codecks 500 on an unsupported server-side filter).
	private string? _docFilter;
	private HashSet<string>? _derivedStatuses;
	private string? _blocked;
	private string? _tag;

	protected override object BuildRequest(CodecksSearchCardsRequest request)
	{
		_docFilter = request.DocFilter;
		_derivedStatuses = string.IsNullOrWhiteSpace(request.DerivedStatus)
			? null
			: request.DerivedStatus.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
				.Select(s => s.ToLowerInvariant()).ToHashSet();
		_blocked = request.Blocked;
		_tag = string.IsNullOrWhiteSpace(request.Tag) ? null : request.Tag.Trim();

		Dictionary<string, object> filter = new()
		{
			["$limit"] = request.Limit ?? 30,
			["$offset"] = request.Offset,
			["$order"] = new[] { "accountSeq" },
		};

		if (request.AccountSeq is int seq)
			filter["accountSeq"] = seq;
		if (!string.IsNullOrWhiteSpace(request.TitleContains))
			filter["title"] = new Dictionary<string, object> { ["op"] = "contains", ["value"] = request.TitleContains };
		if (!string.IsNullOrWhiteSpace(request.Status))
			filter["status"] = request.Status;
		if (!string.IsNullOrWhiteSpace(request.AssigneeId))
			filter["assigneeId"] = request.AssigneeId;
		if (!string.IsNullOrWhiteSpace(request.DeckId))
			filter["deckId"] = request.DeckId;

		Dictionary<object, object> cardsLevel = new()
		{
			[new CodecksFilterKey("cards", filter)] = CardFields,
		};

		// Scope: deck > project > account-wide. Cards aren't a direct child of project,
		// so project scope nests through decks.
		Dictionary<string, object> query;
		if (!string.IsNullOrWhiteSpace(request.DeckId))
			query = new() { [$"deck({request.DeckId})"] = new object[] { cardsLevel } };
		else if (!string.IsNullOrWhiteSpace(request.ProjectId))
			query = new() { [$"project({request.ProjectId})"] = new object[] { new Dictionary<string, object> { ["decks"] = new object[] { cardsLevel } } } };
		else
			query = new() { [$"account({request.AccountId})"] = new object[] { cardsLevel } };

		return new { query };
	}

	// #3b: a project-scoped search's raw Codecks response echoes every deck (most with no matching
	// cards). The `card` entity map already holds ONLY the matched cards in the trimmed shape, so
	// project that into a flat {count, cards[]} and drop the deck echo + _root entirely.
	protected override CallToolResult FormatResponse(string response)
	{
		try
		{
			using JsonDocument doc = JsonDocument.Parse(response);
			JsonElement root = doc.RootElement;
			// exclude → drop doc cards (work only); only → keep only docs; all/null → keep everything.
			bool? wantDoc = _docFilter?.Trim().ToLowerInvariant() switch { "only" => true, "exclude" => false, _ => (bool?)null };
			// blocked is a dependency state (hasBlockingDeps), not a status or tag. only → only blocked; exclude → only unblocked.
			bool? wantBlocked = _blocked?.Trim().ToLowerInvariant() switch { "only" => true, "exclude" => false, _ => (bool?)null };

			List<object> cards = [];
			if (root.TryGetProperty("card", out JsonElement cardMap) && cardMap.ValueKind == JsonValueKind.Object)
				foreach (JsonProperty entry in cardMap.EnumerateObject())
				{
					JsonElement c = entry.Value;
					bool isDocCard = CodecksTrimmedCard.Bool(c, "isDoc") == true || CodecksTrimmedCard.Str(c, "derivedStatus") == "doc";
					if (wantDoc is bool wd && isDocCard != wd)
						continue;
					if (_derivedStatuses is { Count: > 0 })
					{
						string? ds = CodecksTrimmedCard.Str(c, "derivedStatus")?.ToLowerInvariant();
						if (ds is null || !_derivedStatuses.Contains(ds))
							continue;
					}
					if (wantBlocked is bool wb && (CodecksTrimmedCard.Bool(c, "hasBlockingDeps") == true) != wb)
						continue;
					if (_tag is not null && !CodecksTrimmedCard.Tags(c).Contains(_tag, StringComparer.Ordinal))
						continue;

					// US 779: trimmed shape (incl. parentCard) via the shared projection, identical to card_list_hand.
					cards.Add(CodecksTrimmedCard.Build(root, c, entry.Name));
				}
			string text = JsonSerializer.Serialize(new { count = cards.Count, cards }, JsonResponseOptions);
			return new CallToolResult { Content = [new TextContentBlock { Text = text }] };
		}
		catch (JsonException)
		{
			return base.FormatResponse(response); // unexpected shape — fall back to the raw payload
		}
	}
}
