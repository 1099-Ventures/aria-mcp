namespace Ten99.Aria.Integration.Ado.Auth;

/// <summary>
/// Autonomous auth-provider selection for headless consumers: service-principal and managed-identity
/// only. PAT and interactive live in the <c>Ten99.Aria.Integration.Ado.UserAuth</c> package and are not
/// reachable here, so a headless job never pulls in the MSAL/browser stack. Pass
/// <see cref="Headless"/> to <see cref="AdoRestClient"/>. A consumer that needs the attended modes (the
/// MCP) supplies its own selector that also covers PAT/interactive.
/// </summary>
public static class AdoAuthProviders
{
	static readonly ServicePrincipalAuthProvider _servicePrincipal = new();
	static readonly ManagedIdentityAuthProvider _managedIdentity = new();

	public static IAdoAuthProvider Headless(AdoAuthType authType) => authType switch
	{
		AdoAuthType.ServicePrincipal => _servicePrincipal,
		AdoAuthType.ManagedIdentity => _managedIdentity,
		_ => throw new InvalidOperationException(
			$"Auth type '{authType}' is not available to a headless consumer. Service-principal and " +
			"managed-identity are supported here; PAT and interactive need Ten99.Aria.Integration.Ado.UserAuth."),
	};
}
