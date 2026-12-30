using System.Text.Json;

namespace Ten99.Aria.Mcp.Codecks.Operations;

/// <summary>
/// The single source of truth for the trimmed card shape returned by the card list/search tools
/// (<c>card_search</c>, <c>card_list_hand</c>). Both used to hand-roll an identical projection + builder;
/// US 779 consolidated them here so the shape cannot drift between tools.
///
/// The shape carries the "what kind of card is this" triage signals (derivedStatus + isDoc), the vision
/// board relation (US 774) so a thin-but-boarded card isn't mistaken for under-scoped work, and the
/// parent (hero) card FK (US 779) so an agent sees the hierarchy rather than inferring "no parent" from a
/// missing field. parentCard is the scalar UUID (null when none), matching card_get_detail and
/// card_list_by_deck — displayId is one resolve away, and a nested parent projection would hoist parent
/// cards into the same `card` map card_search harvests.
/// </summary>
internal static class CodecksTrimmedCard
{
	/// <summary>The projection to request for each card. Scalar FKs (deckId, parentCard, visionBoard) plus
	/// the nested visionBoard metadata the base injector stamps the /vision/N url onto.</summary>
	public static readonly object[] Fields =
	[
		"cardId", "accountSeq", "title", "deckId", "status", "derivedStatus", "isDoc",
		"hasBlockingDeps", "tags", "parentCard",
		new { visionBoard = new[] { "accountSeq", "state" } },
	];

	/// <summary>Project one card element (from the response's top-level <c>card</c> map) into the trimmed shape.</summary>
	/// <param name="root">The full response root (for relation lookups like the vision board map).</param>
	/// <param name="c">The card element.</param>
	/// <param name="fallbackId">The map key, used when the card element omits its own cardId.</param>
	public static object Build(JsonElement root, JsonElement c, string fallbackId)
	{
		int? seq = Num(c, "accountSeq");
		return new
		{
			cardId = Str(c, "cardId") ?? fallbackId,
			accountSeq = seq,
			// US 771: the UI code ($1i1) alongside the raw number, computed directly as this shape is rebuilt here.
			displayId = seq is int s ? CodecksCardId.ToDisplayId(s) : null,
			title = Str(c, "title"),
			deckId = Str(c, "deckId"),
			status = Str(c, "status"),
			derivedStatus = Str(c, "derivedStatus"),
			isDoc = Bool(c, "isDoc"),
			hasBlockingDeps = Bool(c, "hasBlockingDeps"),
			tags = Tags(c),
			// US 779: parent (hero) card as a scalar UUID FK (null when none) — consistent with card_get_detail
			// and card_list_by_deck, so an agent never infers "unparented" from a field that simply wasn't returned.
			parentCard = Str(c, "parentCard"),
			// US 774: attached vision board (or null); url stamped centrally in MakeApiRequest before this runs.
			visionBoard = BoardFor(root, Str(c, "visionBoard")),
		};
	}

	public static string? Str(JsonElement o, string n) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(n, out JsonElement e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
	public static int? Num(JsonElement o, string n) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(n, out JsonElement e) && e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out int v) ? v : null;
	public static bool? Bool(JsonElement o, string n) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(n, out JsonElement e) && (e.ValueKind == JsonValueKind.True || e.ValueKind == JsonValueKind.False) ? e.GetBoolean() : null;

	// US 774: project the card's scalar visionBoard FK into {id, accountSeq, state, url} via the response's
	// top-level visionBoard map (url already stamped centrally). Null when the card has no board.
	public static object? BoardFor(JsonElement root, string? boardId)
	{
		if (string.IsNullOrEmpty(boardId)
			|| !root.TryGetProperty("visionBoard", out JsonElement map)
			|| map.ValueKind != JsonValueKind.Object
			|| !map.TryGetProperty(boardId, out JsonElement b)
			|| b.ValueKind != JsonValueKind.Object)
			return null;

		return new { id = Str(b, "id") ?? boardId, accountSeq = Num(b, "accountSeq"), state = Str(b, "state"), url = Str(b, "url") };
	}

	// card.tags is a scalar string array: projectTag GUIDs, hero-card accountSeqs, and/or "default".
	public static string[] Tags(JsonElement o) =>
		o.ValueKind == JsonValueKind.Object && o.TryGetProperty("tags", out JsonElement e) && e.ValueKind == JsonValueKind.Array
			? [.. e.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString()! : x.ToString())]
			: [];
}
