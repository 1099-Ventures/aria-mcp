using ModelContextProtocol.Protocol;
using System.Text.Json;
using Ten99.Aria.Mcp.Codecks.Models;

namespace Ten99.Aria.Mcp.Codecks.Operations;

/// <summary>
/// Reads a user's hand (US 776) via <c>account(&lt;id&gt;).queueEntries({cardDoneAt:null, userId})</c>,
/// ordered by <c>sortIndex</c>. Established against the live API: adding a card to a user's hand surfaces
/// it as a <c>queueEntry</c> with <c>cardDoneAt == null</c> — the <c>handCards</c> entity is vestigial
/// (empty) in a current workspace — so the active hand is the not-yet-done queue entries. Each entry's
/// <c>card</c> is projected into the same trimmed shape as <c>card_search</c> (CodecksTrimmedCard, US 779).
///
/// Codecks enforces per-project read ACL on the token: a hand entry whose card sits in a project the token
/// cannot read returns the entry but a <c>null</c> card, so those surface as <c>{sortIndex, card:null}</c>
/// rather than being dropped — the count then reflects the true hand size.
/// </summary>
internal class CodecksListHandOperation(SemaphoreSlim rateLimiter, ref DateTime lastReset)
	: CodecksOperationBaseExtended<CodecksListHandOperation, CodecksHandListRequest>(rateLimiter, ref lastReset)
{
	// Trimmed card shape — the single source of truth, shared with card_search (US 779).
	private static readonly object[] CardFields = CodecksTrimmedCard.Fields;

	protected override object BuildRequest(CodecksHandListRequest request)
	{
		if (string.IsNullOrWhiteSpace(request.UserId))
			throw new ArgumentException("userId is required (whose hand to read).");

		// Dictionary keys are written verbatim ($order/cardDoneAt/userId survive the camelCase policy), and
		// the ambient request options don't ignore nulls, so cardDoneAt:null reaches the API as written —
		// which is what scopes the query to the active hand (done entries carry a timestamp).
		Dictionary<string, object?> filter = new()
		{
			["cardDoneAt"] = null,
			["userId"] = request.UserId,
			["$order"] = "sortIndex",
		};

		Dictionary<object, object> entriesLevel = new()
		{
			[new CodecksFilterKey("queueEntries", filter)] = new object[]
			{
				"sortIndex", "cardDoneAt",
				new { card = CardFields },
			},
		};

		return new
		{
			query = new Dictionary<string, object>
			{
				[$"account({request.AccountId})"] = new object[] { entriesLevel },
			},
		};
	}

	// The queueEntry map holds {sortIndex, cardDoneAt, card:<uuid>, …}; the card map holds the trimmed card
	// (or null when out of token scope). Join them, order by sortIndex, and flatten to {count, hand[]}.
	protected override CallToolResult FormatResponse(string response)
	{
		try
		{
			using JsonDocument doc = JsonDocument.Parse(response);
			JsonElement root = doc.RootElement;
			if (root.ValueKind != JsonValueKind.Object
				|| (root.TryGetProperty("success", out JsonElement ok) && ok.ValueKind == JsonValueKind.False))
				return new CallToolResult { Content = [new TextContentBlock { Text = response }] };

			List<(int sort, object? card)> rows = [];
			if (root.TryGetProperty("queueEntry", out JsonElement entries) && entries.ValueKind == JsonValueKind.Object)
				foreach (JsonProperty e in entries.EnumerateObject())
					rows.Add((CodecksTrimmedCard.Num(e.Value, "sortIndex") ?? int.MaxValue, CardFor(root, CodecksTrimmedCard.Str(e.Value, "card"))));

			rows.Sort((a, b) => a.sort.CompareTo(b.sort));
			List<object> hand = [.. rows.Select(r => new { sortIndex = r.sort == int.MaxValue ? (int?)null : r.sort, card = r.card })];

			string text = JsonSerializer.Serialize(new { count = hand.Count, hand }, JsonResponseOptions);
			return new CallToolResult { Content = [new TextContentBlock { Text = text }] };
		}
		catch (JsonException)
		{
			return base.FormatResponse(response); // unexpected shape — fall back to the raw payload
		}
	}

	// Project the card out of the response's top-level card map into the trimmed shape. Returns null when
	// the entry's card is absent or null (a card in a project the token cannot read).
	static object? CardFor(JsonElement root, string? cardId)
	{
		if (string.IsNullOrEmpty(cardId)
			|| !root.TryGetProperty("card", out JsonElement map)
			|| map.ValueKind != JsonValueKind.Object
			|| !map.TryGetProperty(cardId, out JsonElement c)
			|| c.ValueKind != JsonValueKind.Object)
			return null;

		return CodecksTrimmedCard.Build(root, c, cardId);
	}
}
