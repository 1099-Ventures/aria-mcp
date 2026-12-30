namespace Ten99.Aria.Integration.Graph.Email;

/// <summary>
/// A message to send — provider-neutral, so both the Graph (sendMail) and IMAP (SMTP) backends compose
/// from the same shape. Mechanism only: the service sends whatever the caller hands it; policy about
/// whether/what to send belongs to the caller (agent), not this type.
/// </summary>
public record EmailDraft
{
	/// <summary>Primary recipients (at least one required). Addresses, not display names.</summary>
	public required IReadOnlyList<string> To { get; init; }

	/// <summary>Carbon-copy recipients.</summary>
	public IReadOnlyList<string>? Cc { get; init; }

	/// <summary>Blind carbon-copy recipients.</summary>
	public IReadOnlyList<string>? Bcc { get; init; }

	/// <summary>Subject line.</summary>
	public string? Subject { get; init; }

	/// <summary>Body content, interpreted per <see cref="BodyFormat"/>.</summary>
	public required string Body { get; init; }

	/// <summary>Whether <see cref="Body"/> is plain text (default) or HTML.</summary>
	public EmailBodyFormat BodyFormat { get; init; } = EmailBodyFormat.Text;

	/// <summary>Keep a copy in Sent Items (Graph honours this directly; SMTP backends append to the Sent
	/// folder when they can). Default true.</summary>
	public bool SaveToSentItems { get; init; } = true;

	/// <summary>File attachments to send with the message. Null/empty sends a plain message, exactly as
	/// before (additive — existing callers are unaffected). Each backend realises these natively: Graph as
	/// <c>FileAttachment</c> on the <c>sendMail</c> message, IMAP/SMTP as MimeKit body-builder attachments.
	/// The one-shot <c>sendMail</c> path caps the whole message at ~4 MB base64-inflated on Graph; SMTP is
	/// bounded only by the server's max message size.</summary>
	public IReadOnlyList<OutboundAttachment>? Attachments { get; init; }
}

/// <summary>An attachment to send — provider-neutral, so both backends compose from the same shape. The
/// caller supplies the decoded bytes (from a local file or inline base64); the service hands them to the
/// provider. This is the send-side mirror of <see cref="EmailAttachmentContent"/>.</summary>
public record OutboundAttachment
{
	/// <summary>The file name shown to the recipient (e.g. <c>invoice.pdf</c>).</summary>
	public required string Name { get; init; }

	/// <summary>MIME content type (e.g. <c>application/pdf</c>). Null lets the backend fall back to a generic
	/// type (<c>application/octet-stream</c>); the tool layer infers it from the name's extension when it can.</summary>
	public string? ContentType { get; init; }

	/// <summary>The attachment's raw bytes.</summary>
	public required byte[] Content { get; init; }
}
