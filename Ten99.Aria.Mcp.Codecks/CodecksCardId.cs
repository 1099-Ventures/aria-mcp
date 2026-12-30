using System.Text;
using System.Text.Json.Nodes;

namespace Ten99.Aria.Mcp.Codecks;

/// <summary>
/// Converts between a Codecks card's <c>accountSeq</c> (the plain number the API returns, e.g. 421)
/// and the short code the Codecks UI shows (<c>displayId</c>, e.g. <c>$1i1</c>). They are the same
/// identifier: the code is <c>accountSeq + 811</c> written in bijective base-28 over the alphabet
/// below (no 0, b, d, l, m, n, p or t). Verified against the live UI: 421=$1i1, 432=$1ie, 1476=$2wq.
/// </summary>
internal static class CodecksCardId
{
	private const string Alphabet = "123456789acefghijkoqrsuvwxyz";
	private const long Start = 28 * 29 - 1; // 811

	/// <summary>Encodes an <c>accountSeq</c> as its UI <c>displayId</c>, including the leading <c>$</c>.</summary>
	public static string ToDisplayId(long accountSeq)
	{
		long s = accountSeq + Start;
		StringBuilder sb = new();
		while (s >= 0)
		{
			long m = s % 28;
			sb.Insert(0, Alphabet[(int)m]);
			s = (s - m) / 28 - 1;
		}
		return "$" + sb;
	}

	/// <summary>
	/// Decodes a UI <c>displayId</c> back to its <c>accountSeq</c>. Accepts the code with or without the
	/// leading <c>$</c>. Returns false (and <paramref name="accountSeq"/> = 0) if any character is not in
	/// the alphabet or the result is negative, so a caller can fall back to other id forms.
	/// </summary>
	public static bool TryParseDisplayId(string? value, out long accountSeq)
	{
		accountSeq = 0;
		if (string.IsNullOrWhiteSpace(value))
			return false;

		ReadOnlySpan<char> code = value.AsSpan();
		if (code[0] == '$')
			code = code[1..];
		if (code.IsEmpty)
			return false;

		long s = -1;
		foreach (char ch in code)
		{
			int idx = Alphabet.IndexOf(ch);
			if (idx < 0)
				return false;
			s = (s + 1) * 28 + idx;
		}

		accountSeq = s - Start;
		return accountSeq >= 0;
	}

	/// <summary>
	/// Walks a parsed response tree and stamps <c>displayId</c> onto every object that carries an integer
	/// <c>accountSeq</c> (card-specific in Codecks), so cards everywhere in a payload — top-level, nested, or
	/// in relation maps — carry their UI code. Idempotent: re-running overwrites rather than duplicates.
	/// </summary>
	public static void InjectDisplayIds(JsonNode? node)
	{
		switch (node)
		{
			case JsonObject obj:
				// Snapshot children first: recursion must not observe the displayId we are about to add,
				// and adding a property while enumerating the same object would throw.
				foreach (KeyValuePair<string, JsonNode?> child in new List<KeyValuePair<string, JsonNode?>>(obj))
					InjectDisplayIds(child.Value);
				if (obj.TryGetPropertyValue("accountSeq", out JsonNode? seqNode)
					&& seqNode is JsonValue seqValue && seqValue.TryGetValue(out long seq))
					obj["displayId"] = ToDisplayId(seq);
				break;
			case JsonArray arr:
				foreach (JsonNode? element in arr)
					InjectDisplayIds(element);
				break;
		}
	}
}
