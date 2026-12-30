using Ten99.Aria.Hosting.Mcp.Core;

namespace Ten99.Aria.Mcp.Calendar.O365;

/// <summary>
/// Self-contained entry point for the O365 calendar MCP — the per-tool packaging shape. A thin wrapper
/// over the shared <see cref="AriaMcpLauncher"/>: hands it this assembly's tools and lets the launcher own
/// hosting, config, auth, and the stdio transport. Packaged as a dotnet tool so it runs via <c>dnx</c>.
/// </summary>
internal static class Program
{
	static Task Main(string[] args)
	{
		// Calendar tools call Microsoft Graph, so the shared HttpClient is required. Prepend the default so a
		// caller's explicit --usesHttp still wins (later CLI value overrides).
		string[] argsWithDefaults = ["--usesHttp", "true", .. MapFriendlySwitches(args)];
		return AriaMcpLauncher.RunAsync(typeof(O365CalendarTool).Assembly, argsWithDefaults);
	}

	/// <summary>
	/// Maps friendly CLI switches to the IConfiguration keys the tools read, so config lands under the
	/// <c>Calendar:Auth</c> section (env equivalents <c>Calendar__Auth__ClientId</c>, … bind without mapping).
	/// </summary>
	static string[] MapFriendlySwitches(string[] args)
	{
		string[] mapped = new string[args.Length];
		for (int i = 0; i < args.Length; i++)
			mapped[i] = args[i] switch
			{
				"--tenantId" => "--Calendar:Auth:TenantId",
				"--clientId" => "--Calendar:Auth:ClientId",
				"--clientSecret" => "--Calendar:Auth:ClientSecret",
				"--clientCertThumbprint" => "--Calendar:Auth:ClientCertThumbprint",
				"--clientCertPath" => "--Calendar:Auth:ClientCertPath",
				"--clientCertPassword" => "--Calendar:Auth:ClientCertPassword",
				"--defaultMailbox" => "--Calendar:Auth:DefaultMailbox",
				"--authMode" => "--Calendar:Auth:AuthMode",
				_ => args[i],
			};
		return mapped;
	}
}
