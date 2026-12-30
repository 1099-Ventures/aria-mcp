using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Ten99.Aria.Integration.Ado.Auth;

namespace Ten99.Aria.Integration.Ado;

/// <summary>Result of an ADO REST call: success flag, status, and the raw body.</summary>
public sealed record AdoApiResult(bool Ok, HttpStatusCode Status, string Body);

/// <summary>As <see cref="AdoApiResult"/> plus the response <c>ETag</c> (for wiki upsert).</summary>
public sealed record AdoETagResult(bool Ok, HttpStatusCode Status, string Body, string? ETag);

/// <summary>
/// Raw Azure DevOps REST plumbing with no MCP types, so any .NET caller can use it — the ADO MCP and
/// headless jobs alike. Builds the <c>https://dev.azure.com/{org}</c> base URL, attaches auth resolved
/// per <see cref="AdoOrg.AuthType"/> through the injected provider selector, and returns the raw body.
/// The azure-devops .NET SDK is intentionally not referenced; full control over payload shape is kept.
/// </summary>
public sealed class AdoRestClient
{
	public const string ApiVersion = "7.1";
	public const string OrgBase = "https://dev.azure.com";

	public static readonly JsonSerializerOptions JsonRequestOptions = new()
	{
		WriteIndented = false,
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
	};

	readonly HttpClient _http;
	readonly AdoAuthSettings _settings;
	readonly Func<AdoAuthType, IAdoAuthProvider> _providerFor;

	/// <param name="http">Shared client used for both REST calls and tenant discovery.</param>
	/// <param name="settings">Cross-cutting <c>Ado:Auth</c> settings the providers need.</param>
	/// <param name="providerFor">Selects the auth provider for an org's <see cref="AdoAuthType"/>.
	/// Use <see cref="Auth.AdoAuthProviders.Headless"/> for autonomous-only consumers.</param>
	public AdoRestClient(HttpClient http, AdoAuthSettings settings, Func<AdoAuthType, IAdoAuthProvider> providerFor)
	{
		_http = http;
		_settings = settings;
		_providerFor = providerFor;
	}

	Task<AuthenticationHeaderValue> AuthHeaderAsync(AdoOrg org, CancellationToken ct)
		=> _providerFor(org.AuthType).GetAuthHeaderAsync(org, new AdoAuthContext(_http, _settings), ct);

	/// <summary>
	/// Sends a REST request to <paramref name="org"/>. <paramref name="relativePath"/> is everything after
	/// <c>https://dev.azure.com/{org}/</c> and must NOT include api-version (added here).
	/// </summary>
	public async Task<AdoApiResult> SendAsync(
		HttpMethod method,
		string relativePath,
		AdoOrg org,
		string? jsonBody = null,
		string contentType = "application/json",
		IEnumerable<KeyValuePair<string, string>>? query = null,
		string? apiVersion = null,
		CancellationToken ct = default)
	{
		string url = BuildUrl(org, relativePath, query, apiVersion);

		using HttpRequestMessage request = new(method, url);
		request.Headers.Add("User-Agent", "ARIA-ADO-MCP/1.0");
		request.Headers.Authorization = await AuthHeaderAsync(org, ct);
		request.Headers.Accept.ParseAdd("application/json");

		if (jsonBody is not null)
			request.Content = new StringContent(jsonBody, Encoding.UTF8, contentType);

		using HttpResponseMessage response = await _http.SendAsync(request, ct);
		string body = await response.Content.ReadAsStringAsync(ct);
		return new AdoApiResult(response.IsSuccessStatusCode, response.StatusCode, body);
	}

	/// <summary>Send to an absolute URL (for cross-service endpoints like <c>almsearch.dev.azure.com</c>),
	/// reusing the org's auth. The caller supplies the full URL incl. api-version.</summary>
	public async Task<AdoApiResult> SendAbsoluteAsync(
		HttpMethod method, string absoluteUrl, AdoOrg org, string? jsonBody = null, CancellationToken ct = default)
	{
		using HttpRequestMessage request = new(method, absoluteUrl);
		request.Headers.Add("User-Agent", "ARIA-ADO-MCP/1.0");
		request.Headers.Authorization = await AuthHeaderAsync(org, ct);
		request.Headers.Accept.ParseAdd("application/json");
		if (jsonBody is not null)
			request.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
		using HttpResponseMessage response = await _http.SendAsync(request, ct);
		string body = await response.Content.ReadAsStringAsync(ct);
		return new AdoApiResult(response.IsSuccessStatusCode, response.StatusCode, body);
	}

	/// <summary>Send with optional <c>If-Match</c> and return the response <c>ETag</c> too — needed for
	/// wiki page upsert (create has no ETag; update requires the current one).</summary>
	public async Task<AdoETagResult> SendWithETagAsync(
		HttpMethod method, string relativePath, AdoOrg org,
		string? jsonBody = null, string? ifMatch = null, IEnumerable<KeyValuePair<string, string>>? query = null,
		string? apiVersion = null, CancellationToken ct = default)
	{
		string url = BuildUrl(org, relativePath, query, apiVersion);
		using HttpRequestMessage request = new(method, url);
		request.Headers.Add("User-Agent", "ARIA-ADO-MCP/1.0");
		request.Headers.Authorization = await AuthHeaderAsync(org, ct);
		request.Headers.Accept.ParseAdd("application/json");
		if (!string.IsNullOrEmpty(ifMatch))
			request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
		if (jsonBody is not null)
			request.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
		using HttpResponseMessage response = await _http.SendAsync(request, ct);
		string body = await response.Content.ReadAsStringAsync(ct);
		return new AdoETagResult(response.IsSuccessStatusCode, response.StatusCode, body, response.Headers.ETag?.Tag);
	}

	public static string BuildUrl(AdoOrg org, string relativePath, IEnumerable<KeyValuePair<string, string>>? query = null, string? apiVersion = null)
	{
		string path = relativePath.TrimStart('/');
		StringBuilder sb = new($"{OrgBase}/{Uri.EscapeDataString(org.OrgName)}/{path}");
		sb.Append(path.Contains('?') ? '&' : '?');
		// Most endpoints are GA on 7.1; some (e.g. _apis/connectionData) are preview-only and need a
		// preview api-version. Callers override per request; default is the GA ApiVersion.
		sb.Append("api-version=").Append(apiVersion ?? ApiVersion);
		if (query is not null)
			foreach (KeyValuePair<string, string> kv in query)
				sb.Append('&').Append(Uri.EscapeDataString(kv.Key)).Append('=').Append(Uri.EscapeDataString(kv.Value));
		return sb.ToString();
	}

	/// <summary>POST <c>_apis/wit/workitemsbatch</c> for up to 200 ids, requesting the given fields.</summary>
	public async Task<AdoApiResult> BatchGetAsync(AdoOrg org, IEnumerable<int> ids, IEnumerable<string> fields, CancellationToken ct = default)
	{
		string body = JsonSerializer.Serialize(new { ids = ids.ToArray(), fields = fields.ToArray() }, JsonRequestOptions);
		return await SendAsync(HttpMethod.Post, "_apis/wit/workitemsbatch", org, body, ct: ct);
	}
}
