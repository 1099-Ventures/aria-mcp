using Microsoft.Extensions.Configuration;
using ModelContextProtocol.Protocol;
using System.Text.Json;

namespace Ten99.Aria.Mcp.Codecks.Operations;

/// <summary>
/// Attaches or detaches child cards under a parent (hero) card by read-modify-writing the parent's
/// <c>childCards</c> relation via <c>dispatch/cards/update</c>. The Codecks UI sends the complete
/// <c>childCards</c> array on every change (replace semantics, confirmed by capture), so we read the
/// current list, apply the delta, and write the whole list back — one write, siblings preserved.
/// Parent-centric: the relation lives on the parent, there is no parentId on the child. The UI's
/// <c>sessionId</c> is not required for token auth (same as the other dispatch ops).
/// </summary>
internal sealed class CodecksChildCardsOperation(SemaphoreSlim rateLimiter, ref DateTime lastReset)
	: CodecksOperationBase<CodecksChildCardsOperation>(rateLimiter, ref lastReset)
{
	internal enum Mode { Add, Remove }

	protected override object BuildRequest() => throw new NotSupportedException();

	/// <param name="parentId">The parent (hero) card UUID whose childCards list is edited.</param>
	/// <param name="childIds">One or more child card UUIDs to add or remove.</param>
	public async Task<CallToolResult> ExecuteAsync(IConfiguration config, HttpClient httpClient, Mode mode, string parentId, IReadOnlyList<string> childIds)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(parentId)) return Error("parentId is required.");
			if (childIds is null || childIds.Count == 0) return Error("at least one child card id is required.");
			if (childIds.Any(c => string.Equals(c, parentId, StringComparison.OrdinalIgnoreCase)))
				return Error("a card cannot be its own child.");

			// Read the parent's current childCards, plus the count as a cross-check (see the orphan guard below).
			var readQuery = new
			{
				query = new Dictionary<string, object>
				{
					[$"card({parentId})"] = new object[]
					{
						new Dictionary<string, object> { ["childCards"] = new[] { "cardId" } },
						"count:childCards",
					},
				},
			};
			string readResponse = await MakeApiRequest(config, httpClient, readQuery, "");
			if (!TryReadChildren(readResponse, parentId, out List<string> ids, out int? count, out string? err))
				return Error(err!);

			// Orphan guard: if the count says the parent has children but the relation read came back empty
			// (e.g. the read field name differs from the write field), writing would wipe them. Refuse rather
			// than clobber. Worst case the tool safely declines and we learn the exact read shape.
			if (mode == Mode.Add && count is > 0 && ids.Count == 0)
				return Error($"Parent reports {count} child card(s) but none were read back, so writing would orphan them. Aborted — no change made.");

			List<string> updated = [.. ids];
			bool changed = false;
			if (mode == Mode.Add)
			{
				foreach (string child in childIds)
					if (!updated.Contains(child, StringComparer.OrdinalIgnoreCase)) { updated.Add(child); changed = true; }
			}
			else
			{
				foreach (string child in childIds)
					if (updated.RemoveAll(id => string.Equals(id, child, StringComparison.OrdinalIgnoreCase)) > 0) changed = true;
			}

			if (!changed)
				return Raw(JsonSerializer.Serialize(new Dictionary<string, object?>
				{
					["success"] = true,
					["parentId"] = parentId,
					["childCards"] = updated,
					["note"] = mode == Mode.Add ? "already attached" : "none were attached",
				}, ResponseOptions(config)));

			var payload = new Dictionary<string, object?> { ["id"] = parentId, ["childCards"] = updated };
			string writeResponse = await MakeApiRequest(config, httpClient, payload, "dispatch/cards/update");
			if (!IsDispatchSuccess(writeResponse))
				return Raw(writeResponse);

			return Raw(JsonSerializer.Serialize(new Dictionary<string, object?> { ["success"] = true, ["parentId"] = parentId, ["childCards"] = updated }, ResponseOptions(config)));
		}
		catch (Exception ex)
		{
			return Error(ex.Message);
		}
	}

	// Reads card[parentId].childCards (an array of child-id strings) and the count:childCards number.
	static bool TryReadChildren(string response, string parentId, out List<string> ids, out int? count, out string? error)
	{
		ids = [];
		count = null;
		error = null;
		try
		{
			using JsonDocument doc = JsonDocument.Parse(response);
			JsonElement root = doc.RootElement;
			if (root.TryGetProperty("success", out JsonElement ok) && ok.ValueKind == JsonValueKind.False)
			{ error = response; return false; }
			if (!root.TryGetProperty("card", out JsonElement cards) || cards.ValueKind != JsonValueKind.Object)
			{ error = $"No card data in response. {response}"; return false; }
			if (!cards.TryGetProperty(parentId, out JsonElement card) || card.ValueKind != JsonValueKind.Object)
			{ error = $"Parent card {parentId} not found — check the id and the token's project scope."; return false; }
			if (card.TryGetProperty("childCards", out JsonElement rel) && rel.ValueKind == JsonValueKind.Array)
				foreach (JsonElement e in rel.EnumerateArray())
					if (e.ValueKind == JsonValueKind.String) ids.Add(e.GetString()!);
			if (card.TryGetProperty("count:childCards", out JsonElement cnt) && cnt.ValueKind == JsonValueKind.Number && cnt.TryGetInt32(out int c))
				count = c;
			return true;
		}
		catch (Exception ex)
		{
			error = $"Failed to parse childCards: {ex.Message}";
			return false;
		}
	}

	static bool IsDispatchSuccess(string response)
	{
		try
		{
			using JsonDocument doc = JsonDocument.Parse(response);
			return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("actionId", out _);
		}
		catch { return false; }
	}

	static CallToolResult Raw(string text) => new() { Content = [new TextContentBlock { Text = text }] };
	static CallToolResult Error(string message) => Raw(JsonSerializer.Serialize(new { success = false, error = message }));
}
