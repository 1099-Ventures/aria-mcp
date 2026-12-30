using System.Text.Json.Nodes;

namespace Ten99.Aria.Mcp.Codecks;

/// <summary>
/// Vision-board helpers (US 774). A Codecks Vision Board is a visual canvas attached 1:1 to a card; the
/// board entity is <c>{ id, accountSeq, state }</c> and the UI addresses it purely by its per-account
/// sequence as <c>https://{workspace-slug}.codecks.io/vision/{accountSeq}</c> (there is no <c>$</c>-style
/// code for boards — that encoding is card-only). The board's canvas CONTENTS are not handled here: they
/// live on a separate realtime <c>wss://api.codecks.io/room/vision-board/&lt;id&gt;</c> channel (binary,
/// cookie auth) that the org API token cannot reach. This surfaces board metadata and the link only.
/// </summary>
internal static class CodecksVisionBoard
{
	/// <summary>The UI link for a board, from the active workspace slug and the board's <c>accountSeq</c>.</summary>
	public static string Url(string slug, long accountSeq) => $"https://{slug}.codecks.io/vision/{accountSeq}";

	/// <summary>
	/// Enriches every board in a parsed response's top-level <c>visionBoard</c> map: adds the UI <c>url</c>
	/// (from <paramref name="slug"/> + the board's <c>accountSeq</c>) and removes any <c>displayId</c> that
	/// <see cref="CodecksCardId.InjectDisplayIds"/> wrongly stamped on it — a board's <c>accountSeq</c> is the
	/// <c>/vision/N</c> number, not a card code, so it must not carry a card-style display code. Must run
	/// AFTER display-id injection. No-op when there is no board map; the <c>url</c> is simply omitted when the
	/// slug is unknown (single-token setup with no configured account slug).
	/// </summary>
	public static void InjectUrls(JsonNode? root, string? slug)
	{
		if (root is not JsonObject obj
			|| !obj.TryGetPropertyValue("visionBoard", out JsonNode? vb)
			|| vb is not JsonObject map)
			return;

		foreach (KeyValuePair<string, JsonNode?> entry in map)
		{
			if (entry.Value is not JsonObject board)
				continue;

			// A board's accountSeq is the /vision/N link number, never a card $-code.
			board.Remove("displayId");

			if (!string.IsNullOrWhiteSpace(slug)
				&& board.TryGetPropertyValue("accountSeq", out JsonNode? seqNode)
				&& seqNode is JsonValue seqValue && seqValue.TryGetValue(out long seq))
				board["url"] = Url(slug!, seq);
		}
	}
}
