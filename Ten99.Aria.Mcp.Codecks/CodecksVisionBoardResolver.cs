using Microsoft.Extensions.Configuration;
using ModelContextProtocol.Protocol;
using System.Text.Json;
using Ten99.Aria.Mcp.Codecks.Models;
using Ten99.Aria.Mcp.Codecks.Operations;

namespace Ten99.Aria.Mcp.Codecks;

/// <summary>
/// Resolves a vision-board identifier — the board UUID, the board <c>accountSeq</c> (the <c>/vision/N</c>
/// number), or a full <c>…/vision/N</c> link — to the board UUID the API needs (US 774). Mirrors
/// <see cref="CodecksCardResolver"/>: a UUID (anything not reducible to a trailing number) passes through;
/// a number is looked up through <c>account(&lt;id&gt;).visionBoards({accountSeq})</c>. Boards have no
/// <c>$</c>-style code, so there is no display-code branch.
/// </summary>
internal static class CodecksVisionBoardResolver
{
	public static async Task<(string? Uuid, CallToolResult? Error)> ResolveAsync(IConfiguration config, HttpClient httpClient, string? boardId)
	{
		if (string.IsNullOrWhiteSpace(boardId))
			return (null, ErrorResult("A vision board id is required (board UUID, the /vision/N number, or a /vision/N link)."));

		// Accept a bare number or the trailing number of a /vision/N link as the board accountSeq; anything
		// else (a UUID) passes through. A UUID's final path segment is the hyphenated GUID, never all-digits.
		string trimmed = boardId.Trim();
		int slash = trimmed.LastIndexOf('/');
		string tail = slash >= 0 ? trimmed[(slash + 1)..] : trimmed;
		if (tail.Length == 0 || !tail.All(char.IsDigit) || !int.TryParse(tail, out int boardSeq))
			return (trimmed, null);

		string? accountId = await CodecksCardResolver.ResolveAccountIdAsync(config, httpClient);
		if (string.IsNullOrEmpty(accountId))
			return (null, ErrorResult("Could not resolve the active account to look up the vision board number."));

		CallToolResult listResult = await new CodecksListVisionBoardsOperation(CodecksRateLimit.Limiter, ref CodecksRateLimit.LastReset)
			.Execute(config, httpClient, new CodecksVisionBoardRequest { AccountId = accountId, AccountSeq = boardSeq });
		string? uuid = ExtractFirstBoardId(listResult);
		if (string.IsNullOrEmpty(uuid))
			return (null, ErrorResult($"No vision board found with number /vision/{boardSeq} in the active account."));

		return (uuid, null);
	}

	private static CallToolResult ErrorResult(string message)
		=> new() { Content = [new TextContentBlock { Text = JsonSerializer.Serialize(new { success = false, error = message }) }] };

	/// <summary>Pulls the first board UUID out of a <see cref="CodecksListVisionBoardsOperation"/> result's flat <c>{count, boards:[{id,…}]}</c> shape.</summary>
	private static string? ExtractFirstBoardId(CallToolResult result)
	{
		if (result.Content.FirstOrDefault() is not TextContentBlock block || string.IsNullOrEmpty(block.Text))
			return null;
		try
		{
			using JsonDocument doc = JsonDocument.Parse(block.Text);
			if (doc.RootElement.TryGetProperty("boards", out JsonElement boards) && boards.ValueKind == JsonValueKind.Array)
				foreach (JsonElement entry in boards.EnumerateArray())
					if (entry.TryGetProperty("id", out JsonElement id) && id.ValueKind == JsonValueKind.String)
						return id.GetString();
		}
		catch (JsonException) { /* fall through to null — caller returns a clean not-found */ }
		return null;
	}
}
