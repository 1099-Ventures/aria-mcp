namespace Ten99.Aria.Integration.Graph.Email;

/// <summary>A draft's <b>editable</b> shape, read back by id — the state an agent inspects before calling
/// edit. Distinct from <see cref="EmailMessage"/> (the reading view of a received message): this exposes the
/// raw fields you would change (recipients, subject, body) plus attachment ids and the reply linkage, not a
/// rendered body. Provider-neutral.</summary>
public record DraftContent
{
    public required string Id { get; init; }
    public string? Subject { get; init; }
    public IReadOnlyList<string> To { get; init; } = [];
    public IReadOnlyList<string> Cc { get; init; } = [];
    public IReadOnlyList<string> Bcc { get; init; } = [];
    public string? Body { get; init; }
    public EmailBodyFormat BodyFormat { get; init; } = EmailBodyFormat.Text;

    /// <summary>The draft's attachments, metadata only (ids for remove-on-edit; no bytes).</summary>
    public IReadOnlyList<EmailAttachmentInfo> Attachments { get; init; } = [];

    /// <summary>True when the draft threads onto an existing conversation (a reply draft).</summary>
    public bool IsReply { get; init; }

    /// <summary>The conversation this draft belongs to — the key used to validate a reply target on edit.</summary>
    public string? ConversationId { get; init; }

    /// <summary>The parent message this draft replies to, as an Internet message id (the <c>In-Reply-To</c>
    /// header), where the backend exposes one. Null for a standalone draft.</summary>
    public string? InReplyToInternetMessageId { get; init; }

    public string? ParentFolderId { get; init; }
    public string? WebLink { get; init; }
}

/// <summary>The changes to apply to an existing draft. Every field is optional; a null leaves that part of the
/// draft untouched (a non-null, possibly empty, recipient list REPLACES that line). Attachments are added from
/// <see cref="AddAttachments"/> and removed by id via <see cref="RemoveAttachmentIds"/>.</summary>
public record DraftEdit
{
    public IReadOnlyList<string>? To { get; init; }
    public IReadOnlyList<string>? Cc { get; init; }
    public IReadOnlyList<string>? Bcc { get; init; }
    public string? Subject { get; init; }
    public string? Body { get; init; }
    public EmailBodyFormat? BodyFormat { get; init; }

    /// <summary>Attachments to add to the draft (reuses the send-side outbound shape + upload-session path).</summary>
    public IReadOnlyList<OutboundAttachment>? AddAttachments { get; init; }

    /// <summary>Attachment ids to remove (ids come from <see cref="DraftContent.Attachments"/>).</summary>
    public IReadOnlyList<string>? RemoveAttachmentIds { get; init; }

    /// <summary>An assertion of the message this draft replies to (a backend message id). When supplied, the
    /// edit VALIDATES the draft still threads onto that message before changing anything; it never re-threads a
    /// draft in place. A mismatch returns <see cref="DraftEditStatus.ConfirmationRequired"/> and makes no
    /// change until the caller re-submits with <see cref="ConfirmReplyRetarget"/>.</summary>
    public string? InReplyToMessageId { get; init; }

    /// <summary>Set true to proceed with the edit even though the draft's reply target differs from
    /// <see cref="InReplyToMessageId"/> — the explicit "yes, treat this as the different reply it now is"
    /// acknowledgement. Ignored when <see cref="InReplyToMessageId"/> is null or already matches.</summary>
    public bool ConfirmReplyRetarget { get; init; }
}

public enum DraftEditStatus
{
    /// <summary>The edit was applied.</summary>
    Applied,
    /// <summary>The asserted reply target did not match the draft; nothing was changed. Re-submit with
    /// <see cref="DraftEdit.ConfirmReplyRetarget"/> to proceed anyway.</summary>
    ConfirmationRequired,
    /// <summary>No draft with that id was found in the mailbox.</summary>
    NotFound,
}

/// <summary>The outcome of an <c>EditDraftAsync</c> call. On <see cref="DraftEditStatus.Applied"/>,
/// <see cref="Draft"/> carries the updated draft. On <see cref="DraftEditStatus.ConfirmationRequired"/> the
/// reply-target fields explain the mismatch and no change was made.</summary>
public record DraftEditResult
{
    public required DraftEditStatus Status { get; init; }
    public DraftResult? Draft { get; init; }

    /// <summary>The reply target the draft currently threads onto (an Internet message id), or a note that it
    /// is a standalone draft — populated when confirmation is required.</summary>
    public string? CurrentReplyTarget { get; init; }

    /// <summary>The reply target the caller asserted (derived from <see cref="DraftEdit.InReplyToMessageId"/>)
    /// — populated when confirmation is required.</summary>
    public string? RequestedReplyTarget { get; init; }

    public string? Detail { get; init; }
}
