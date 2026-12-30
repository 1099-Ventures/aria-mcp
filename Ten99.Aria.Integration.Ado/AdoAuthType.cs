namespace Ten99.Aria.Integration.Ado;

/// <summary>
/// How a consumer authenticates to an organization. Declared per-org in the MCP registry
/// (<c>~/.claude/.ado-mcp-orgs.json</c>) as <c>authType</c>. All four modes are implemented; headless
/// consumers use only <see cref="ServicePrincipal"/> / <see cref="ManagedIdentity"/> (the attended
/// modes live in the UserAuth package).
/// </summary>
public enum AdoAuthType
{
	/// <summary>Personal Access Token (secret sourced from config/env, never the registry).</summary>
	Pat,

	/// <summary>Interactive browser OAuth (cross-tenant).</summary>
	Interactive,

	/// <summary>Managed identity (DefaultAzureCredential) for deployed agents.</summary>
	ManagedIdentity,

	/// <summary>Service principal (autonomous, no browser).</summary>
	ServicePrincipal,
}

public static class AdoAuthTypeParser
{
	/// <summary>Parses the registry's <c>authType</c> string. Unknown/blank values map to
	/// <see cref="AdoAuthType.Interactive"/> (the registry's prevailing default).</summary>
	public static AdoAuthType Parse(string? value) => value?.Trim().ToLowerInvariant() switch
	{
		"pat" => AdoAuthType.Pat,
		"interactive" or "oauth" or "web" => AdoAuthType.Interactive,
		"managedidentity" or "managed-identity" or "msi" => AdoAuthType.ManagedIdentity,
		"serviceprincipal" or "service-principal" or "sp" => AdoAuthType.ServicePrincipal,
		_ => AdoAuthType.Interactive,
	};
}
