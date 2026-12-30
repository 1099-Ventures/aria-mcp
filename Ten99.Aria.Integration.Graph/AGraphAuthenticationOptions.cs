using System.Linq;

namespace Ten99.Aria.Integration.Graph;

/// <summary>
/// Abstract base for a Graph MCP's <c>&lt;Section&gt;:Auth</c> configuration — the Entra credential block and the
/// delegated-scope machinery shared by every Graph-backed server (email, calendar, and future ones). A concrete
/// config inherits this, carries its own <c>[ConfigurationSection]</c> attribute and domain-specific settings,
/// and supplies the three per-server specifics via the abstract members below. Consumed by
/// <see cref="GraphClientBuilder"/>, which is generic over this type so the auth wiring and per-mode validation
/// live in one place and cannot drift between servers.
/// </summary>
public abstract class AGraphAuthenticationOptions
{
    public string? TenantId { get; set; }
    public string? ClientId { get; set; }

    /// <summary>Client secret for the <c>servicePrincipal</c> (app-only) auth mode. Supply this OR a client
    /// certificate. Not used by <c>interactive</c> or <c>managedIdentity</c>.</summary>
    public string? ClientSecret { get; set; }

    /// <summary>Service-principal client certificate by store thumbprint (CurrentUser then LocalMachine "My").
    /// A certificate wins over a secret when both are set. Alternative to <see cref="ClientCertPath"/>.</summary>
    public string? ClientCertThumbprint { get; set; }

    /// <summary>Service-principal client certificate from a file — PFX/PKCS#12, or a PEM holding cert + key.
    /// Use <see cref="ClientCertPassword"/> for an encrypted PFX. Alternative to <see cref="ClientCertThumbprint"/>.</summary>
    public string? ClientCertPath { get; set; }

    /// <summary>Password for an encrypted PFX given by <see cref="ClientCertPath"/> (ignored for PEM).</summary>
    public string? ClientCertPassword { get; set; }

    /// <summary>True when a client certificate source (thumbprint or file) is configured.</summary>
    public bool HasClientCertificate =>
        !string.IsNullOrWhiteSpace(ClientCertThumbprint) || !string.IsNullOrWhiteSpace(ClientCertPath);

    public string? DefaultMailbox { get; set; }

    /// <summary>Auth mode: <c>servicePrincipal</c> (default — app-only, needs a secret/cert + admin consent),
    /// <c>interactive</c> (desktop browser sign-in as the signed-in user, delegated scopes, token cache), or
    /// <c>managedIdentity</c> (Azure MI, app-only, no secret). <c>clientcredential</c> is a back-compat alias
    /// for <c>servicePrincipal</c>.</summary>
    public string? AuthMode { get; set; }

    /// <summary>True when <see cref="AuthMode"/> selects the interactive delegated flow.</summary>
    public bool IsInteractive => string.Equals(AuthMode?.Trim(), "interactive", System.StringComparison.OrdinalIgnoreCase);

    /// <summary>REPLACE the default delegated scope set entirely with exactly these. Short names
    /// (<c>Mail.ReadWrite</c>) or full URLs; an element may itself be space/comma-separated. Mutually exclusive
    /// with <see cref="AdditionalScopes"/>.</summary>
    public string[]? Scopes { get; set; }

    /// <summary>ADD these to the default delegated scope set. Short names or full URLs; an element may itself be
    /// space/comma-separated. Mutually exclusive with <see cref="Scopes"/>.</summary>
    public string[]? AdditionalScopes { get; set; }

    /// <summary>The server's configuration section (e.g. <c>O365:Auth</c>) — used only in diagnostics so error
    /// text names the right keys. Should match the derived class's <c>[ConfigurationSection]</c>.</summary>
    protected abstract string ConfigSectionName { get; }

    /// <summary>The server's token-cache namespace (e.g. <c>aria-o365-mcp</c>), kept distinct per server so
    /// side-by-side MCP instances never share — and clobber — a cache entry.</summary>
    protected abstract string TokenCacheNamespace { get; }

    /// <summary>The server's default delegated Graph scopes for interactive sign-in (offline_access is added
    /// automatically by Azure.Identity). Full URLs.</summary>
    public abstract string[] DefaultDelegatedScopes { get; }

    /// <summary>The delegated scopes to actually request. <see cref="Scopes"/> replaces the default set;
    /// <see cref="AdditionalScopes"/> extends it; the two are mutually exclusive. Names are normalised — bare
    /// names get the Graph resource prefix, delimited elements are split, duplicates dropped.</summary>
    public string[] ResolveDelegatedScopes()
    {
        var replace = Normalize(Scopes);
        var add = Normalize(AdditionalScopes);

        if (replace.Length > 0 && add.Length > 0)
            throw new System.InvalidOperationException(
                $"{ConfigSectionName}:Scopes and {ConfigSectionName}:AdditionalScopes are mutually exclusive — "
                + "Scopes replaces the default set, AdditionalScopes extends it. Set one, not both.");

        if (replace.Length > 0)
            return replace;
        if (add.Length > 0)
            return [.. DefaultDelegatedScopes.Concat(add).Distinct()];
        return DefaultDelegatedScopes;
    }

    /// <summary>Per-account token-cache name: the server's <see cref="TokenCacheNamespace"/> plus the sign-in
    /// account (the configured mailbox), sanitised to a cache/file-safe segment. The cache name MUST be unique
    /// per sign-in account — otherwise side-by-side MCP instances for different mailboxes collide on one cache
    /// and clobber each other's auth.</summary>
    public string BuildTokenCacheName(string? account)
    {
        string id = string.IsNullOrWhiteSpace(account) ? "default" : account.Trim().ToLowerInvariant();
        string safe = new([.. id.Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '-')]);
        return $"{TokenCacheNamespace}.{safe}";
    }

    // Flatten (an element may be space/comma-separated), prefix bare names with the Graph resource, and dedupe —
    // so ["Mail.ReadWrite","User.Read"] and ["Mail.ReadWrite User.Read"] resolve identically.
    private static string[] Normalize(string[]? raw)
        => raw is null || raw.Length == 0
            ? []
            : [.. raw
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .SelectMany(s => s.Split([' ', ','], System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries))
                .Select(s => s.Contains("://") ? s : $"https://graph.microsoft.com/{s}")
                .Distinct()];
}
