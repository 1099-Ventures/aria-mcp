using System.Net.Http.Headers;

namespace Ten99.Aria.Integration.Ado.Auth;

/// <summary>
/// Supplies the HTTP Authorization header for a given org. Providers live behind this seam so the
/// REST client stays auth-agnostic: the autonomous providers (service-principal, managed-identity)
/// ship here; the attended ones (PAT, interactive) ship in the UserAuth package. Async because token
/// acquisition is I/O (AAD + tenant discovery).
/// </summary>
public interface IAdoAuthProvider
{
	/// <summary>Builds the Authorization header for <paramref name="org"/>, or throws when it cannot.</summary>
	Task<AuthenticationHeaderValue> GetAuthHeaderAsync(AdoOrg org, AdoAuthContext context, CancellationToken ct = default);
}

/// <summary>Ambient dependencies a provider may need: the shared <see cref="HttpClient"/> (for tenant
/// discovery) and the resolved <see cref="AdoAuthSettings"/> (Entra app client id, cache dir).</summary>
public sealed record AdoAuthContext(HttpClient Http, AdoAuthSettings Settings);
