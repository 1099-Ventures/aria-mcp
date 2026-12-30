using Ten99.Aria.Integration.Ado;
using Ten99.Aria.Integration.Ado.Auth;
using Ten99.Aria.Integration.Ado.UserAuth;

namespace Ten99.Aria.Mcp.Ado;

/// <summary>
/// The MCP's auth-provider selector: covers all four modes, wiring the autonomous providers
/// (service-principal, managed-identity) from the core integration library and the attended ones
/// (PAT, interactive) from the UserAuth package. Passed to <see cref="AdoRestClient"/> so the MCP keeps
/// its full cross-tenant / interactive reach while the REST plumbing lives in the library. A headless
/// consumer uses <see cref="AdoAuthProviders.Headless"/> instead and never references UserAuth.
/// </summary>
internal static class McpAdoAuthProviders
{
	static readonly PatAuthProvider _pat = new();
	static readonly InteractiveAuthProvider _interactive = new();
	static readonly ServicePrincipalAuthProvider _servicePrincipal = new();
	static readonly ManagedIdentityAuthProvider _managedIdentity = new();

	public static IAdoAuthProvider ProviderFor(AdoAuthType authType) => authType switch
	{
		AdoAuthType.Pat => _pat,
		AdoAuthType.Interactive => _interactive,
		AdoAuthType.ServicePrincipal => _servicePrincipal,
		AdoAuthType.ManagedIdentity => _managedIdentity,
		_ => throw new InvalidOperationException($"Auth type '{authType}' is not recognised."),
	};
}
