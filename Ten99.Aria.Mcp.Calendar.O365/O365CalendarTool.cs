using Microsoft.Extensions.Configuration;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using Ten99.Aria.Common.Secrets;
using Ten99.Aria.Integration.Graph;
using Ten99.Aria.Integration.Graph.Calendar;
using Ten99.Aria.Mcp.Calendar.O365.Configuration;

// Debug Cmd: --mcp "…/Ten99.Aria.Mcp.Calendar.O365.dll" --usesHttp true --userSecrets "Ten99.Aria.Mcp.Calendar.O365.Configuration.CalendarConfiguration, Ten99.Aria.Mcp.Calendar.O365"
namespace Ten99.Aria.Mcp.Calendar.O365;

[McpServerToolType]
public static class O365CalendarTool
{
	[McpServerTool(Name = "calendar_health")]
	[Description("Test the O365 Graph calendar connection and mailbox access. Builds the configured auth and "
		+ "reads the mailbox's time zone + working hours (a cheap authenticated probe), returning the auth mode, "
		+ "the resolved mailbox, and that work-time context when reachable, or the error when not. Targets "
		+ "`mailbox` (a UPN) or the configured default when omitted.")]
	public static async Task<CallToolResult> Health(
		IConfiguration configuration,
		HttpClient httpClient,
		string? mailbox = null,
		UserSecretHelper<CalendarConfiguration>? typedSecrets = null,
		ISecretHelper? genericSecrets = null,
		CancellationToken cancellationToken = default)
	{
		try
		{
			var (service, resolvedMailbox) = await CreateServiceFromConfigAsync(configuration, typedSecrets, genericSecrets, mailbox, cancellationToken);
			string? authModeRaw = typedSecrets?.Settings?.AuthMode ?? configuration["Calendar:Auth:AuthMode"];
			string authMode = GraphClientBuilder.ParseAuthMode(authModeRaw).ToString();

			var work = await service.GetWorkTimeAsync(resolvedMailbox, cancellationToken);
			var payload = new
			{
				ok = true,
				authMode,
				mailbox = resolvedMailbox,
				timeZone = work.TimeZone,
				workingHours = work.WorkingHours,
			};
			return Json(payload);
		}
		catch (Exception ex)
		{
			return InputError($"Calendar health check failed: {ex.Message}");
		}
	}

	[McpServerTool(Name = "calendar_read_events")]
	[Description("List calendar events overlapping a time window, recurrences expanded, newest-start first is "
		+ "NOT used — events are ordered by start ascending. Window: pass `start` and/or `end` (ISO-8601, e.g. "
		+ "2026-11-10 or 2026-11-10T09:00:00Z); when `start` is omitted it defaults to now, and when `end` is "
		+ "omitted it defaults to `start` + `days` (default 7). Targets `mailbox` (a UPN — your own or a shared "
		+ "mailbox you can access) or the configured default. `calendarId` selects a non-default calendar. Times "
		+ "are returned in UTC; each event also carries its original start time zone. Lean rows: subject, start/"
		+ "end, location, organizer, attendees + responses, online-meeting join URL, showAs, recurrence flag.")]
	public static async Task<CallToolResult> ReadEvents(
		IConfiguration configuration,
		HttpClient httpClient,
		string? mailbox = null,
		string? start = null,
		string? end = null,
		int days = 7,
		string? calendarId = null,
		int maxResults = 50,
		UserSecretHelper<CalendarConfiguration>? typedSecrets = null,
		ISecretHelper? genericSecrets = null,
		CancellationToken cancellationToken = default)
	{
		try
		{
			if (ResolveWindow(start, end, days, out var startDto, out var endDto) is { } werr) return InputError(werr);

			var (service, resolvedMailbox) = await CreateServiceFromConfigAsync(configuration, typedSecrets, genericSecrets, mailbox, cancellationToken);
			var events = await service.GetEventsAsync(resolvedMailbox, startDto, endDto, calendarId, maxResults, cancellationToken);

			var payload = new
			{
				mailbox = resolvedMailbox,
				window = new { start = startDto, end = endDto },
				count = events.Count,
				events,
			};
			return Json(payload);
		}
		catch (Exception ex)
		{
			return InputError($"Error reading events: {ex.Message}");
		}
	}

	[McpServerTool(Name = "calendar_read_freebusy")]
	[Description("Get free/busy for one or more schedules (mailboxes or resources) over a window, via Graph "
		+ "getSchedule. `schedules` is a comma/semicolon-separated list of UPNs/addresses; when omitted it "
		+ "defaults to the acting `mailbox`. Window as in calendar_read_events (`start`/`end`/`days`). "
		+ "`intervalMinutes` sets the availability-view granularity (default 30). Returns, per schedule, the "
		+ "availability view string, busy slots, and working hours (which carry each person's time zone — useful "
		+ "for multi-timezone scheduling). Works under both delegated and app-only auth.")]
	public static async Task<CallToolResult> ReadFreeBusy(
		IConfiguration configuration,
		HttpClient httpClient,
		string? schedules = null,
		string? mailbox = null,
		string? start = null,
		string? end = null,
		int days = 1,
		int intervalMinutes = 30,
		UserSecretHelper<CalendarConfiguration>? typedSecrets = null,
		ISecretHelper? genericSecrets = null,
		CancellationToken cancellationToken = default)
	{
		try
		{
			if (ResolveWindow(start, end, days, out var startDto, out var endDto) is { } werr) return InputError(werr);

			var (service, resolvedMailbox) = await CreateServiceFromConfigAsync(configuration, typedSecrets, genericSecrets, mailbox, cancellationToken);
			var targets = SplitAddresses(schedules);
			IReadOnlyList<string> scheduleList = targets.Count > 0 ? targets : [resolvedMailbox];

			var result = await service.GetFreeBusyAsync(resolvedMailbox, scheduleList, startDto, endDto, intervalMinutes, cancellationToken);
			var payload = new
			{
				mailbox = resolvedMailbox,
				window = new { start = startDto, end = endDto },
				intervalMinutes,
				count = result.Count,
				schedules = result,
			};
			return Json(payload);
		}
		catch (Exception ex)
		{
			return InputError($"Error reading free/busy: {ex.Message}");
		}
	}

	[McpServerTool(Name = "calendar_find_times")]
	[Description("Suggest candidate meeting times for a set of attendees, via Graph findMeetingTimes. "
		+ "`attendees` is a comma/semicolon-separated list of UPNs/addresses; `durationMinutes` the meeting "
		+ "length (default 30). Optional window (`start`/`end`/`days`) constrains the search; `maxCandidates` "
		+ "caps suggestions (default 20). Returns ranked slots with a confidence score and per-attendee "
		+ "availability, or an emptySuggestionsReason when none fit. IMPORTANT: findMeetingTimes is "
		+ "delegated-only at Graph — under app-only (service-principal/managed-identity) auth it is not "
		+ "supported and will error; an autonomous agent should use calendar_read_freebusy and pick slots itself.")]
	public static async Task<CallToolResult> FindTimes(
		IConfiguration configuration,
		HttpClient httpClient,
		string attendees,
		string? mailbox = null,
		int durationMinutes = 30,
		string? start = null,
		string? end = null,
		int days = 7,
		int maxCandidates = 20,
		UserSecretHelper<CalendarConfiguration>? typedSecrets = null,
		ISecretHelper? genericSecrets = null,
		CancellationToken cancellationToken = default)
	{
		try
		{
			var attendeeList = SplitAddresses(attendees);
			if (attendeeList.Count == 0) return InputError("Provide at least one attendee (comma/semicolon-separated UPNs/addresses).");

			DateTimeOffset? windowStart = null, windowEnd = null;
			if (!string.IsNullOrWhiteSpace(start) || !string.IsNullOrWhiteSpace(end))
			{
				if (ResolveWindow(start, end, days, out var s, out var e) is { } werr) return InputError(werr);
				windowStart = s;
				windowEnd = e;
			}

			var (service, resolvedMailbox) = await CreateServiceFromConfigAsync(configuration, typedSecrets, genericSecrets, mailbox, cancellationToken);
			var result = await service.FindMeetingTimesAsync(resolvedMailbox, attendeeList, durationMinutes, windowStart, windowEnd, maxCandidates, cancellationToken);

			var payload = new
			{
				mailbox = resolvedMailbox,
				durationMinutes,
				emptySuggestionsReason = result.EmptySuggestionsReason,
				count = result.Suggestions.Count,
				suggestions = result.Suggestions,
			};
			return Json(payload);
		}
		catch (Exception ex)
		{
			return InputError($"Error finding meeting times: {ex.Message}");
		}
	}

	[McpServerTool(Name = "calendar_read_worktime")]
	[Description("Read a mailbox's working-time context — its time zone and working hours (days, start/end) — "
		+ "from Graph mailbox settings (MailboxSettings.Read). Targets `mailbox` (a UPN) or the configured "
		+ "default. The per-day work location (office/remote) is a delegated-only Graph feature and is NOT "
		+ "returned here. Underpins multi-timezone scheduling.")]
	public static async Task<CallToolResult> ReadWorkTime(
		IConfiguration configuration,
		HttpClient httpClient,
		string? mailbox = null,
		UserSecretHelper<CalendarConfiguration>? typedSecrets = null,
		ISecretHelper? genericSecrets = null,
		CancellationToken cancellationToken = default)
	{
		try
		{
			var (service, resolvedMailbox) = await CreateServiceFromConfigAsync(configuration, typedSecrets, genericSecrets, mailbox, cancellationToken);
			var work = await service.GetWorkTimeAsync(resolvedMailbox, cancellationToken);
			return Json(work);
		}
		catch (Exception ex)
		{
			return InputError($"Error reading work time: {ex.Message}");
		}
	}

	// ---- wiring + helpers (mirrors the email MCP) ----

	private static async Task<(ICalendarService service, string mailbox)> CreateServiceFromConfigAsync(
		IConfiguration configuration,
		UserSecretHelper<CalendarConfiguration>? typedSecrets,
		ISecretHelper? genericSecrets,
		string? mailboxOverride = null,
		CancellationToken ct = default)
	{
		var config = new CalendarConfiguration
		{
			TenantId = typedSecrets?.Settings?.TenantId ?? configuration["Calendar:Auth:TenantId"],
			ClientId = typedSecrets?.Settings?.ClientId ?? configuration["Calendar:Auth:ClientId"],
			ClientSecret = typedSecrets?.Settings?.ClientSecret ?? configuration["Calendar:Auth:ClientSecret"],
			ClientCertThumbprint = typedSecrets?.Settings?.ClientCertThumbprint ?? configuration["Calendar:Auth:ClientCertThumbprint"],
			ClientCertPath = typedSecrets?.Settings?.ClientCertPath ?? configuration["Calendar:Auth:ClientCertPath"],
			ClientCertPassword = typedSecrets?.Settings?.ClientCertPassword ?? configuration["Calendar:Auth:ClientCertPassword"],
			DefaultMailbox = typedSecrets?.Settings?.DefaultMailbox ?? configuration["Calendar:Auth:DefaultMailbox"],
			AuthMode = typedSecrets?.Settings?.AuthMode ?? configuration["Calendar:Auth:AuthMode"],
			Scopes = typedSecrets?.Settings?.Scopes ?? configuration.GetSection("Calendar:Auth:Scopes").Get<string[]>(),
			AdditionalScopes = typedSecrets?.Settings?.AdditionalScopes ?? configuration.GetSection("Calendar:Auth:AdditionalScopes").Get<string[]>(),
		};

		// Per-call `mailbox` wins over the configured default. The credential is the same either way (the mailbox
		// is just the /users/{mailbox} URL segment); reaching a shared mailbox needs Calendars.ReadWrite.Shared.
		string? mailbox = string.IsNullOrWhiteSpace(mailboxOverride) ? config.DefaultMailbox : mailboxOverride.Trim();
		if (string.IsNullOrEmpty(mailbox))
			throw new InvalidOperationException("No mailbox: pass a `mailbox` (UPN) or configure Calendar:Auth:DefaultMailbox.");

		var graphClient = await GraphClientBuilder.BuildAsync(config, mailbox, ct);
		var service = new GraphCalendarService(graphClient);
		return (service, mailbox);
	}

	private static readonly JsonSerializerOptions JsonOptions = new()
	{
		DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
	};

	private static CallToolResult Json(object payload)
		=> new() { Content = [new TextContentBlock { Text = JsonSerializer.Serialize(payload, JsonOptions) }] };

	private static CallToolResult InputError(string message) => new()
	{
		IsError = true,
		Content = [new TextContentBlock { Text = message }],
	};

	// Resolve a [start, end) window from optional ISO-8601 bounds and a day span. start defaults to now; end
	// defaults to start + days. Returns null on success (both out values set) or an error message.
	private static string? ResolveWindow(string? start, string? end, int days, out DateTimeOffset startDto, out DateTimeOffset endDto)
	{
		startDto = DateTimeOffset.UtcNow;
		endDto = startDto;

		if (!string.IsNullOrWhiteSpace(start))
		{
			if (ParseIso(start, nameof(start), out var s) is { } e1) return e1;
			startDto = s!.Value;
		}
		if (!string.IsNullOrWhiteSpace(end))
		{
			if (ParseIso(end, nameof(end), out var e) is { } e2) return e2;
			endDto = e!.Value;
		}
		else
		{
			if (days <= 0) return "`days` must be positive when `end` is omitted.";
			endDto = startDto.AddDays(days);
		}

		if (endDto <= startDto) return "The window is empty: `end` must be after `start`.";
		return null;
	}

	private static string? ParseIso(string s, string paramName, out DateTimeOffset? value)
	{
		value = null;
		if (DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture,
				DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var dt))
		{
			value = dt;
			return null;
		}
		return $"Invalid {paramName} '{s}': expected an ISO-8601 date or datetime, e.g. 2026-11-10 or 2026-11-10T09:00:00Z.";
	}

	// Split a recipient/schedule argument on comma OR semicolon (both common in mail clients), trimmed + non-empty.
	private static IReadOnlyList<string> SplitAddresses(string? addresses)
		=> string.IsNullOrWhiteSpace(addresses)
			? []
			: addresses.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
