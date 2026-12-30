using Ten99.Aria.Common.Attributes;
using Ten99.Aria.Integration.Graph;

namespace Ten99.Aria.Mcp.Email.O365.Configuration
{
	[ConfigurationSection("O365:Auth")]
	public class O365EmailConfiguration : AGraphAuthenticationOptions
	{
		protected override string ConfigSectionName => "O365:Auth";
		protected override string TokenCacheNamespace => "aria-o365-mcp";

		/// <summary>Delegated Graph Mail scopes for interactive sign-in (offline_access is added automatically by
		/// Azure.Identity). Covers read + modify (mark read, move, delete) + send, plus the signed-in user's own
		/// profile via /me (display name; no admin consent — shared/other mailboxes need User.ReadBasic.All, #513).</summary>
		public override string[] DefaultDelegatedScopes =>
		[
			"https://graph.microsoft.com/Mail.ReadWrite",
			"https://graph.microsoft.com/Mail.ReadWrite.Shared",
			"https://graph.microsoft.com/Mail.Send",
			"https://graph.microsoft.com/User.Read",
		];

		/// <summary>Operator-declared estate: additional mailbox UPNs (comma/space/semicolon-separated) that
		/// <c>email_read_mailboxes</c> should probe for reachability, on top of <see cref="AGraphAuthenticationOptions.DefaultMailbox"/>.
		/// Graph has no reliable "shared mailboxes I can access" enumeration, so the discoverable set is
		/// operator-declared rather than auto-discovered. Set via <c>O365__Auth__Mailboxes</c>.</summary>
		public string? Mailboxes { get; set; }

		/// <summary>When true (the default), <c>BodyPreview</c> on list results is scrubbed of bearer-shaped
		/// secrets (magic/reset links, one-time codes) before it leaves the process — previews flow to a model on
		/// every page, so this is default-on transport hygiene (#508). Operator toggle, not a
		/// per-call/model-controlled flag. Set <c>O365__Auth__RedactBodyPreview=false</c> to disable.</summary>
		public bool RedactBodyPreview { get; set; } = true;

		/// <summary>Operator switch for the <c>email_send</c> tool. Default <c>false</c> — outbound send is
		/// <b>off unless an operator opts in</b> (a deliberately safe default for an irreversible, outward action).
		/// Set <c>O365__Auth__AllowSend=true</c> to enable sending. The MCP stays a mechanism — once enabled it
		/// does not itself decide whether to send (that policy belongs to the agent); this is the operator's
		/// on/off gate, not a per-call/model-controlled flag.</summary>
		public bool AllowSend { get; set; } = false;

		/// <summary>Max attachment size (bytes) that <c>email_read_attachment</c> will return inline as base64.
		/// Above this the caller must pass <c>saveToDirectory</c> to write the file to disk instead (no size limit).
		/// Default 30 MB — the common O365 tenant attachment ceiling. Base64 inflates ~33%, so large inline
		/// fetches are heavy on the model context; prefer <c>saveToDirectory</c> for big files. Set via
		/// <c>O365__Auth__MaxInlineAttachmentBytes</c>.</summary>
		public long MaxInlineAttachmentBytes { get; set; } = 30L * 1024 * 1024;

		/// <summary>Max total attachment size (bytes) <c>email_send</c> will attach in one message — the sum of all
		/// attachments is checked before the Graph call and rejected with a clear message above this, so a
		/// too-large send fails fast rather than with an opaque Graph error. Default 150 MB (Graph's per-message
		/// maximum). <c>email_send</c> uses one-shot <c>sendMail</c> for small totals (≤3 MB) and a draft +
		/// upload-session (chunked) for larger ones. Set via <c>O365__Auth__MaxOutboundAttachmentBytes</c>.</summary>
		public long MaxOutboundAttachmentBytes { get; set; } = 150L * 1024 * 1024;
	}
}
