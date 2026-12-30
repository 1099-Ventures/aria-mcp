using Microsoft.Extensions.Configuration;
using ModelContextProtocol.Protocol;
using System.Text.Json;
using Ten99.Aria.Mcp.Codecks.Models;
using Ten99.Aria.Mcp.Codecks.Operations;

namespace Ten99.Aria.Mcp.Codecks;

/// <summary>
/// Resolves a card identifier in any of the three forms a caller might hold — the card UUID, the human
/// card number (<c>accountSeq</c>, e.g. 1141), or the Codecks UI code / <c>displayId</c> (e.g. <c>$1i1</c>)
/// — to the UUID the Codecks API needs for card-scoped reads and mutations. US 771: every card tool resolves
/// through here so "look at card $1i1" / "update card 1141" works without the caller knowing the encoding.
/// Codecks answers an opaque HTTP 500 if handed a card number directly, so a number/code is always looked up.
/// </summary>
internal static class CodecksCardResolver
{
	/// <summary>
	/// Resolves <paramref name="cardId"/> to a card UUID. A value that is already a UUID (or any non-numeric,
	/// non-<c>$</c> id) is returned unchanged. Returns a pre-built error <see cref="CallToolResult"/> instead
	/// when the id is blank, a malformed code, or a number that matches no card in the active account.
	/// </summary>
	public static async Task<(string? Uuid, CallToolResult? Error)> ResolveAsync(IConfiguration config, HttpClient httpClient, string? cardId)
	{
		if (string.IsNullOrWhiteSpace(cardId))
			return (null, ErrorResult("A card id is required (card UUID, the card number, or the UI code like $1i1)."));

		// Only a bare number or a $-prefixed UI code needs resolving; the $ disambiguates a code from a raw
		// seq. Anything else is taken to be the UUID and passed through untouched.
		int? seq = null;
		if (cardId.StartsWith('$'))
		{
			if (!CodecksCardId.TryParseDisplayId(cardId, out long codeSeq))
				return (null, ErrorResult($"'{cardId}' is not a valid card code."));
			seq = (int)codeSeq;
		}
		else if (cardId.All(char.IsDigit) && int.TryParse(cardId, out int numSeq))
		{
			seq = numSeq;
		}

		if (seq is not int cardSeq)
			return (cardId, null);

		// Cards nest under account(<id>), so resolution needs the active account GUID first.
		string? accountId = await ResolveAccountIdAsync(config, httpClient);
		if (string.IsNullOrEmpty(accountId))
			return (null, ErrorResult("Could not resolve the active account to look up the card number."));

		// Reuse the proven search operation (account(<id>)->cards with $order/$offset) rather than a bespoke
		// query — a hand-rolled resolve query that omitted $order came back empty.
		CallToolResult resolveResult = await new CodecksSearchCardsOperation(CodecksRateLimit.Limiter, ref CodecksRateLimit.LastReset)
			.Execute(config, httpClient, new CodecksSearchCardsRequest { AccountId = accountId, AccountSeq = cardSeq, Limit = 1 });
		string? uuid = ExtractFirstCardId(resolveResult);
		if (string.IsNullOrEmpty(uuid))
			return (null, ErrorResult($"No card found with number #{cardSeq} ({CodecksCardId.ToDisplayId(cardSeq)}) in the active account."));

		return (uuid, null);
	}

	private static CallToolResult ErrorResult(string message)
		=> new() { Content = [new TextContentBlock { Text = JsonSerializer.Serialize(new { success = false, error = message }) }] };

	/// <summary>Resolves the active account GUID from the token via <c>org_get_account_info</c> (used both here and to scope account-wide card searches).</summary>
	public static async Task<string?> ResolveAccountIdAsync(IConfiguration config, HttpClient httpClient)
	{
		CallToolResult accountResult = await new CodecksGetAccountInfoOperation(CodecksRateLimit.Limiter, ref CodecksRateLimit.LastReset).Execute(config, httpClient);
		return ExtractAccountId(accountResult);
	}

	private static string? ExtractAccountId(CallToolResult result)
	{
		if (result.Content.FirstOrDefault() is not TextContentBlock block || string.IsNullOrEmpty(block.Text))
			return null;
		try
		{
			using JsonDocument doc = JsonDocument.Parse(block.Text);
			if (doc.RootElement.TryGetProperty("_root", out JsonElement root)
				&& root.TryGetProperty("account", out JsonElement account)
				&& account.ValueKind == JsonValueKind.String)
				return account.GetString();
		}
		catch (JsonException) { /* fall through to null */ }
		return null;
	}

	/// <summary>
	/// Pulls the first card UUID out of a <see cref="CodecksSearchCardsOperation"/> result. That operation
	/// reshapes the raw Codecks response into the flat <c>{count, cards:[{cardId,…}]}</c> form, so read the
	/// first element's <c>cardId</c> — not a "card" entity map (which the formatted shape no longer carries).
	/// </summary>
	private static string? ExtractFirstCardId(CallToolResult result)
	{
		if (result.Content.FirstOrDefault() is not TextContentBlock block || string.IsNullOrEmpty(block.Text))
			return null;
		try
		{
			using JsonDocument doc = JsonDocument.Parse(block.Text);
			if (doc.RootElement.TryGetProperty("cards", out JsonElement cards)
				&& cards.ValueKind == JsonValueKind.Array)
				foreach (JsonElement entry in cards.EnumerateArray())
					if (entry.TryGetProperty("cardId", out JsonElement id) && id.ValueKind == JsonValueKind.String)
						return id.GetString();
		}
		catch (JsonException) { /* fall through to null — caller returns a clean not-found */ }
		return null;
	}
}
