using Poe2MapSort.Core.Parsing;

namespace Poe2MapSort.Core.Capture;

/// <summary>
/// A snapshot of the Windows clipboard. Version must increase whenever clipboard contents
/// change; the real adapter uses GetClipboardSequenceNumber for this value.
/// </summary>
public sealed record ClipboardSnapshot(long Version, string? Text);

public sealed record ClipboardReadResult(
    bool Success,
    long Version,
    string? Text,
    string? Error)
{
    public static ClipboardReadResult Ok(long version, string? text) =>
        new(true, version, text, null);

    public static ClipboardReadResult Failure(string error) =>
        new(false, 0, null, error);
}

public sealed record CopyCommandSendResult(bool Success, string? Error)
{
    public static CopyCommandSendResult Ok() => new(true, null);

    public static CopyCommandSendResult Failure(string error) => new(false, error);
}

/// <summary>
/// Reads the current clipboard without changing it. The adapter should retry transient
/// OpenClipboard failures; returning a non-version-changing snapshot is fine.
/// </summary>
public interface IClipboardTextAccessor
{
    ClipboardReadResult TryRead();
}

/// <summary>
/// Sends the game's Ctrl+C copy gesture to the foreground window. No keyboard hook or game
/// process interaction belongs in an implementation.
/// </summary>
public interface ICopyCommandSender
{
    CopyCommandSendResult SendCopy();
}

public enum ItemTextCaptureStatus
{
    Captured,
    ClipboardUnchanged,
    ClipboardEmpty,
    ClipboardReadFailed,
    CopyInputFailed
}

/// <summary>
/// Text captured through the clipboard plus its parse result. Captured does not mean the text
/// was a complete map; inspect Parsed.IsAutoManageable before using it for automation.
/// </summary>
public sealed record ItemTextCaptureResult(
    ItemTextCaptureStatus Status,
    string? Text,
    ParsedTooltip? Parsed,
    string? Error)
{
    public static ItemTextCaptureResult Failure(
        ItemTextCaptureStatus status,
        string? error) =>
        new(status, null, null, error);

    public static ItemTextCaptureResult Captured(
        string text,
        ParsedTooltip parsed) =>
        new(ItemTextCaptureStatus.Captured, text, parsed, null);
}

/// <summary>
/// Polls for a new clipboard version after asking the game to copy the hovered item. The
/// implementation never parses stale clipboard text: unchanged versions end in a timeout.
/// </summary>
public sealed class ItemTextCapturer
{
    private readonly IClipboardTextAccessor _clipboard;
    private readonly ICopyCommandSender _copySender;
    private readonly ItemTextParser _parser;
    private readonly TimeSpan _timeout;
    private readonly TimeSpan _pollInterval;

    public ItemTextCapturer(
        IClipboardTextAccessor clipboard,
        ICopyCommandSender copySender,
        ItemTextParser parser,
        TimeSpan? timeout = null,
        TimeSpan? pollInterval = null)
    {
        ArgumentNullException.ThrowIfNull(clipboard);
        ArgumentNullException.ThrowIfNull(copySender);
        ArgumentNullException.ThrowIfNull(parser);

        _clipboard = clipboard;
        _copySender = copySender;
        _parser = parser;
        _timeout = timeout ?? TimeSpan.FromMilliseconds(1200);
        _pollInterval = pollInterval ?? TimeSpan.FromMilliseconds(25);

        if (_timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), "Timeout must be positive.");
        }

        if (_pollInterval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(pollInterval), "Poll interval must be positive.");
        }
    }

    public async Task<ItemTextCaptureResult> CaptureAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var baseline = _clipboard.TryRead();
        if (!baseline.Success)
        {
            return ItemTextCaptureResult.Failure(
                ItemTextCaptureStatus.ClipboardReadFailed,
                baseline.Error ?? "The clipboard could not be read before copying.");
        }

        var sent = _copySender.SendCopy();
        if (!sent.Success)
        {
            return ItemTextCaptureResult.Failure(
                ItemTextCaptureStatus.CopyInputFailed,
                sent.Error ?? "The Ctrl+C input could not be sent.");
        }

        var deadline = Environment.TickCount64 + (long)Math.Ceiling(_timeout.TotalMilliseconds);
        var sawSuccessfulPoll = false;
        var lastPollError = (string?)null;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var current = _clipboard.TryRead();
            if (!current.Success)
            {
                lastPollError = current.Error ?? "The clipboard could not be read after copying.";
            }
            else
            {
                sawSuccessfulPoll = true;
                if (current.Version != baseline.Version)
                {
                    if (string.IsNullOrWhiteSpace(current.Text))
                    {
                        return ItemTextCaptureResult.Failure(
                            ItemTextCaptureStatus.ClipboardEmpty,
                            "The clipboard changed, but it contains no text. The hovered item may not have copied.");
                    }

                    return ItemTextCaptureResult.Captured(
                        current.Text,
                        _parser.Parse(current.Text));
                }
            }

            var remaining = deadline - Environment.TickCount64;
            if (remaining <= 0)
            {
                break;
            }

            await Task.Delay(
                TimeSpan.FromMilliseconds(Math.Min(_pollInterval.TotalMilliseconds, remaining)),
                cancellationToken);
        }

        if (!sawSuccessfulPoll)
        {
            return ItemTextCaptureResult.Failure(
                ItemTextCaptureStatus.ClipboardReadFailed,
                lastPollError ?? "The clipboard could not be read after copying.");
        }

        return ItemTextCaptureResult.Failure(
            ItemTextCaptureStatus.ClipboardUnchanged,
            "The clipboard version did not change. Make sure the mouse is hovering over the item and the game is in the foreground.");
    }
}
