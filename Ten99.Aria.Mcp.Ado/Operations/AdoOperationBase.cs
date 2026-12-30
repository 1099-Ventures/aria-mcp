using Microsoft.Extensions.Configuration;
using ModelContextProtocol.Protocol;
using System.Net;
using System.Text.Json;
using Ten99.Aria.Integration.Ado;
using Ten99.Aria.Mcp.Ado.Models;

namespace Ten99.Aria.Mcp.Ado.Operations;

/// <summary>
/// Shared base for every ADO operation: resolves the active org from the MCP's registry/config, formats
/// lean <see cref="CallToolResult"/> responses, and adapts the MCP's config-driven call shape onto the
/// provider-neutral <see cref="AdoRestClient"/> in <c>Ten99.Aria.Integration.Ado</c>. The REST plumbing
/// and auth now live in that library; this base keeps the MCP-specific concerns (IConfiguration org
/// resolution, the four-way auth selector <see cref="McpAdoAuthProviders"/>, and CallToolResult shaping).
/// </summary>
internal abstract class AdoOperationBase
{
	protected const string ApiVersion = AdoRestClient.ApiVersion;
	protected const string OrgBase = AdoRestClient.OrgBase;

	/// <summary>Request-body serialization shared with the REST client (camelCase, skip nulls).</summary>
	protected static readonly JsonSerializerOptions JsonRequestOptions = AdoRestClient.JsonRequestOptions;

	private static readonly JsonSerializerOptions JsonResponseCompact = new() { WriteIndented = false };
	private static readonly JsonSerializerOptions JsonResponseIndented = new() { WriteIndented = true };

	/// <summary>Builds a REST client for the current call: binds <c>Ado:Auth</c> settings and hands the
	/// client the MCP's full four-way provider selector (PAT/interactive from UserAuth, SP/MI from core).</summary>
	private static AdoRestClient Client(IConfiguration config, HttpClient httpClient)
	{
		AdoAuthSettings settings = config.GetSection("Ado:Auth").Get<AdoAuthSettings>() ?? new AdoAuthSettings();
		return new AdoRestClient(httpClient, settings, McpAdoAuthProviders.ProviderFor);
	}

	/// <summary>An iteration client over the current call's REST client — the MCP's iteration tool shims
	/// delegate their ADO calls to it and project the DTOs it returns.</summary>
	protected static AdoIterationClient IterationClient(IConfiguration config, HttpClient httpClient)
		=> new(Client(config, httpClient));

	/// <summary>Compact (default) vs indented response serialization, per <c>Ado:IndentResponses</c>.</summary>
	protected static JsonSerializerOptions ResponseOptions(IConfiguration config)
	{
		AdoConfiguration cfg = LoadConfig(config);
		return cfg.IndentResponses ? JsonResponseIndented : JsonResponseCompact;
	}

	protected static AdoConfiguration LoadConfig(IConfiguration config)
		=> AdoConfigLoader.Load(config);

	/// <summary>Resolves the active org, throwing a clear error when none is selected.</summary>
	protected static AdoOrg ResolveOrg(IConfiguration config)
	{
		AdoConfiguration cfg = LoadConfig(config);
		AdoOrg? org = AdoOrgState.Resolve(cfg);
		if (org is null)
			throw new InvalidOperationException(
				cfg.Orgs.Count == 0
					? $"No organizations in the registry ({AdoOrgRegistry.DefaultPath}). Add one, or pass --config with an inline Ado:Orgs for testing."
					: "No active organization. Set a per-project default (--default-org / Ado__DefaultOrg) or call org_switch.");
		return org;
	}

	/// <summary>The authenticated user's id (via <c>_apis/connectionData</c>), or null. Needed for
	/// PR autocomplete (<c>autoCompleteSetBy</c>) and casting a vote as the current user.</summary>
	protected static async Task<string?> GetAuthenticatedUserIdAsync(IConfiguration config, HttpClient httpClient, AdoOrg org)
	{
		ApiResult r = await SendAsync(config, httpClient, HttpMethod.Get, "_apis/connectionData", org, apiVersion: "7.1-preview");
		if (!r.Ok)
			return null;
		using JsonDocument doc = JsonDocument.Parse(r.Body);
		return doc.RootElement.TryGetProperty("authenticatedUser", out JsonElement u)
			&& u.TryGetProperty("id", out JsonElement id) && id.ValueKind == JsonValueKind.String
			? id.GetString()
			: null;
	}

	protected sealed record ApiResult(bool Ok, HttpStatusCode Status, string Body);

	/// <summary>
	/// Sends a REST request to the active org. <paramref name="relativePath"/> is everything after
	/// <c>https://dev.azure.com/{org}/</c> and must NOT include api-version (added downstream).
	/// </summary>
	protected static async Task<ApiResult> SendAsync(
		IConfiguration config,
		HttpClient httpClient,
		HttpMethod method,
		string relativePath,
		AdoOrg org,
		string? jsonBody = null,
		string contentType = "application/json",
		IEnumerable<KeyValuePair<string, string>>? query = null,
		string? apiVersion = null)
	{
		AdoApiResult r = await Client(config, httpClient)
			.SendAsync(method, relativePath, org, jsonBody, contentType, query, apiVersion);
		return new ApiResult(r.Ok, r.Status, r.Body);
	}

	/// <summary>Send to an absolute URL (for cross-service endpoints like <c>almsearch.dev.azure.com</c>),
	/// reusing the org's auth. The caller supplies the full URL incl. api-version.</summary>
	protected static async Task<ApiResult> SendAbsoluteAsync(
		IConfiguration config, HttpClient httpClient, HttpMethod method, string absoluteUrl, AdoOrg org, string? jsonBody = null)
	{
		AdoApiResult r = await Client(config, httpClient).SendAbsoluteAsync(method, absoluteUrl, org, jsonBody);
		return new ApiResult(r.Ok, r.Status, r.Body);
	}

	/// <summary>Send with optional <c>If-Match</c> and return the response <c>ETag</c> too — needed for
	/// wiki page upsert (create has no ETag; update requires the current one).</summary>
	protected static async Task<(bool Ok, HttpStatusCode Status, string Body, string? ETag)> SendWithETagAsync(
		IConfiguration config, HttpClient httpClient, HttpMethod method, string relativePath, AdoOrg org,
		string? jsonBody = null, string? ifMatch = null, IEnumerable<KeyValuePair<string, string>>? query = null, string? apiVersion = null)
	{
		AdoETagResult r = await Client(config, httpClient)
			.SendWithETagAsync(method, relativePath, org, jsonBody, ifMatch, query, apiVersion);
		return (r.Ok, r.Status, r.Body, r.ETag);
	}

	protected static string BuildUrl(AdoOrg org, string relativePath, IEnumerable<KeyValuePair<string, string>>? query = null, string? apiVersion = null)
		=> AdoRestClient.BuildUrl(org, relativePath, query, apiVersion);

	/// <summary>POST <c>_apis/wit/workitemsbatch</c> for up to 200 ids, requesting the given fields.</summary>
	protected static async Task<ApiResult> BatchGetAsync(
		IConfiguration config, HttpClient httpClient, AdoOrg org, IEnumerable<int> ids, IEnumerable<string> fields)
	{
		AdoApiResult r = await Client(config, httpClient).BatchGetAsync(org, ids, fields);
		return new ApiResult(r.Ok, r.Status, r.Body);
	}

	/// <summary>Projects a <c>{value:[...]}</c> work-item collection into the compact list shape.</summary>
	protected static List<Dictionary<string, object?>> ProjectList(JsonElement root, IEnumerable<string>? extraFields, bool plainText)
	{
		List<Dictionary<string, object?>> items = [];
		if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("value", out JsonElement value) && value.ValueKind == JsonValueKind.Array)
			foreach (JsonElement wi in value.EnumerateArray())
				items.Add(WorkItemProjection.Compact(wi, extraFields, plainText));
		return items;
	}

	// ---- Response helpers -------------------------------------------------

	protected static CallToolResult Json(object payload, IConfiguration config)
		=> new() { Content = [new TextContentBlock { Text = JsonSerializer.Serialize(payload, ResponseOptions(config)) }] };

	protected static CallToolResult ApiError(string operation, ApiResult result, IConfiguration config)
		=> Json(new
		{
			success = false,
			operation,
			statusCode = (int)result.Status,
			error = Summarize(result.Body)
		}, config);

	/// <summary>As <see cref="ApiError(string, ApiResult, IConfiguration)"/> but for a failure surfaced by the
	/// integration library as an <see cref="AdoApiException"/> (same vendor-error projection).</summary>
	protected static CallToolResult ApiError(string operation, AdoApiException ex, IConfiguration config)
		=> Json(new
		{
			success = false,
			operation,
			statusCode = (int)ex.Status,
			error = Summarize(ex.Body)
		}, config);

	protected static CallToolResult Failure(string operation, string message, IConfiguration config)
		=> Json(new { success = false, operation, error = message }, config);

	// --- Work-item link helpers (shared by wit_add_link / wit_remove_link) ---

	/// <summary>Friendly link-type names → ADO rel reference names. A value already containing a '.' is treated
	/// as a full rel ref name and passed through, so any link type ADO supports is reachable. Shared so the add
	/// and remove paths speak exactly the same vocabulary.</summary>
	protected static string ResolveRel(string linkType)
	{
		string key = linkType.Trim();
		if (key.Contains('.'))
			return key;

		return key.ToLowerInvariant() switch
		{
			"parent" => "System.LinkTypes.Hierarchy-Reverse",
			"child" => "System.LinkTypes.Hierarchy-Forward",
			"related" => "System.LinkTypes.Related",
			"successor" => "System.LinkTypes.Dependency-Forward",
			"predecessor" => "System.LinkTypes.Dependency-Reverse",
			"duplicate" => "System.LinkTypes.Duplicate-Forward",
			"duplicate-of" or "duplicateof" => "System.LinkTypes.Duplicate-Reverse",
			_ => throw new ArgumentException(
				$"Unknown linkType '{linkType}'. Use parent|child|related|successor|predecessor|duplicate|duplicate-of, "
				+ "or a full rel reference name (e.g. System.LinkTypes.Related)."),
		};
	}

	/// <summary>A relation url ends in the target work item id: .../_apis/wit/workItems/{id}.</summary>
	protected static int? TailId(string? url)
	{
		if (string.IsNullOrEmpty(url))
			return null;
		int slash = url.LastIndexOf('/');
		return slash >= 0 && int.TryParse(url.AsSpan(slash + 1), out int n) ? n : null;
	}

	/// <summary>Pulls the ADO error "message" out of a failure body, falling back to the raw text.</summary>
	private static string Summarize(string body)
	{
		try
		{
			using JsonDocument doc = JsonDocument.Parse(body);
			if (doc.RootElement.TryGetProperty("message", out JsonElement msg) && msg.ValueKind == JsonValueKind.String)
				return msg.GetString() ?? body;
		}
		catch (JsonException) { /* not JSON — return raw */ }
		return body.Length > 600 ? body[..600] : body;
	}
}
