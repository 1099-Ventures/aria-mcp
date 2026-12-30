using Ten99.Aria.Common.Attributes;
using Ten99.Aria.Integration.Graph;

namespace Ten99.Aria.Mcp.Calendar.O365.Configuration
{
	[ConfigurationSection("Calendar:Auth")]
	public class CalendarConfiguration : AGraphAuthenticationOptions
	{
		protected override string ConfigSectionName => "Calendar:Auth";
		protected override string TokenCacheNamespace => "aria-calendar-mcp";

		/// <summary>Delegated Graph scopes for interactive sign-in (offline_access is added automatically by
		/// Azure.Identity). Covers calendar read/write, shared mailboxes, mailbox settings (working hours/
		/// timezone), and the signed-in user's own profile.</summary>
		public override string[] DefaultDelegatedScopes =>
		[
			"https://graph.microsoft.com/Calendars.ReadWrite",
			"https://graph.microsoft.com/Calendars.ReadWrite.Shared",
			"https://graph.microsoft.com/MailboxSettings.Read",
			"https://graph.microsoft.com/User.Read",
		];

		/// <summary>Operator switch for the calendar write tools (create/update/cancel/respond/import — later
		/// stories). Default <c>false</c>: mutations are off unless an operator opts in, mirroring the email MCP's
		/// <c>AllowSend</c>. Read tools are unaffected. Set <c>Calendar__Auth__AllowWrite=true</c> to enable. This
		/// is the operator's on/off gate, not a per-call/model-controlled flag.</summary>
		public bool AllowWrite { get; set; } = false;
	}
}
