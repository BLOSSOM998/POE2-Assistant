using Poe2MapSort.Core.Capture;

namespace Poe2MapSort.Core.Tests;

public sealed class ItemTextCapturerTests
{
    private const string ValidTooltip =
        "物品種類: 換界石\n階級: 15\n稀有度: 稀有\n物品稀有度: +35%";

    [Fact]
    public async Task Capture_NewClipboardVersion_ReturnsParsedMap()
    {
        var clipboard = new FakeClipboard(1, "old text");
        var sender = new FakeClipboardCopySender(() =>
        {
            clipboard.Version = 2;
            clipboard.Text = ValidTooltip;
        });
        var capturer = CreateCapturer(clipboard, sender);

        var result = await capturer.CaptureAsync();

        Assert.Equal(ItemTextCaptureStatus.Captured, result.Status);
        Assert.Equal(ValidTooltip, result.Text);
        Assert.NotNull(result.Parsed);
        Assert.True(result.Parsed!.IsAutoManageable);
        Assert.Equal(15, result.Parsed.Map!.Tier);
        Assert.Equal(35m, Assert.Single(result.Parsed.Map.Affixes).Value);
    }

    [Fact]
    public async Task Capture_UnchangedVersion_DoesNotParseStaleClipboard()
    {
        var clipboard = new FakeClipboard(7, ValidTooltip);
        var sender = new FakeClipboardCopySender(() => { });
        var capturer = CreateCapturer(clipboard, sender, timeoutMs: 40, pollMs: 5);

        var result = await capturer.CaptureAsync();

        Assert.Equal(ItemTextCaptureStatus.ClipboardUnchanged, result.Status);
        Assert.Null(result.Text);
        Assert.Null(result.Parsed);
        Assert.Contains("did not change", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Capture_ChangedClipboardWithoutText_IsReportedAsEmpty()
    {
        var clipboard = new FakeClipboard(1, "old text");
        var sender = new FakeClipboardCopySender(() =>
        {
            clipboard.Version = 2;
            clipboard.Text = null;
        });
        var capturer = CreateCapturer(clipboard, sender);

        var result = await capturer.CaptureAsync();

        Assert.Equal(ItemTextCaptureStatus.ClipboardEmpty, result.Status);
        Assert.Null(result.Parsed);
    }

    [Fact]
    public async Task Capture_CopyInputFailure_DoesNotReturnClipboardText()
    {
        var clipboard = new FakeClipboard(1, ValidTooltip);
        var sender = new FakeClipboardCopySender(() => { })
        {
            Result = CopyCommandSendResult.Failure("SendInput failed.")
        };
        var capturer = CreateCapturer(clipboard, sender);

        var result = await capturer.CaptureAsync();

        Assert.Equal(ItemTextCaptureStatus.CopyInputFailed, result.Status);
        Assert.Null(result.Text);
        Assert.Equal("SendInput failed.", result.Error);
    }

    [Fact]
    public async Task Capture_UnparseableNewText_IsCapturedButNotAutoManageable()
    {
        var clipboard = new FakeClipboard(1, "old text");
        var sender = new FakeClipboardCopySender(() =>
        {
            clipboard.Version = 2;
            clipboard.Text = "这不是一张地图";
        });
        var capturer = CreateCapturer(clipboard, sender);

        var result = await capturer.CaptureAsync();

        Assert.Equal(ItemTextCaptureStatus.Captured, result.Status);
        Assert.Equal("这不是一张地图", result.Text);
        Assert.NotNull(result.Parsed);
        Assert.Null(result.Parsed!.Map);
        Assert.False(result.Parsed.IsAutoManageable);
        Assert.NotEmpty(result.Parsed.Issues);
    }

    [Fact]
    public async Task Capture_ClipboardFailureAfterCopy_ReturnsReadFailed()
    {
        var clipboard = new FakeClipboard(1, "old text");
        var sender = new FakeClipboardCopySender(clipboard.FailSubsequentReads);
        var capturer = CreateCapturer(clipboard, sender, timeoutMs: 40, pollMs: 5);

        var result = await capturer.CaptureAsync();

        Assert.Equal(ItemTextCaptureStatus.ClipboardReadFailed, result.Status);
        Assert.Null(result.Parsed);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    public async Task Capture_InitialClipboardFailure_DoesNotSendCopyInput()
    {
        var clipboard = new FakeClipboard(1, "old text")
        {
            NextResult = ClipboardReadResult.Failure("Clipboard is locked.")
        };
        var sender = new FakeClipboardCopySender(() => { });
        var capturer = CreateCapturer(clipboard, sender);

        var result = await capturer.CaptureAsync();

        Assert.Equal(ItemTextCaptureStatus.ClipboardReadFailed, result.Status);
        Assert.Equal("Clipboard is locked.", result.Error);
        Assert.Equal(0, sender.SendCount);
    }

    [Fact]
    public async Task Capture_CancellationStopsPolling()
    {
        var clipboard = new FakeClipboard(1, "old text");
        var sender = new FakeClipboardCopySender(() => { });
        var capturer = CreateCapturer(clipboard, sender, timeoutMs: 2000, pollMs: 20);
        using var cancellation = new CancellationTokenSource(30);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => capturer.CaptureAsync(cancellation.Token));
    }

    private static ItemTextCapturer CreateCapturer(
        FakeClipboard clipboard,
        FakeClipboardCopySender sender,
        int timeoutMs = 500,
        int pollMs = 1) =>
        new(
            clipboard,
            sender,
            TestFixtures.CreateParser(),
            TimeSpan.FromMilliseconds(timeoutMs),
            TimeSpan.FromMilliseconds(pollMs));

    private sealed class FakeClipboard : IClipboardTextAccessor
    {
        public FakeClipboard(long version, string? text)
        {
            Version = version;
            Text = text;
        }

        public long Version { get; set; }

        public string? Text { get; set; }

        public ClipboardReadResult? NextResult { get; set; }

        private bool _failAfterFirstRead;
        private int _readCount;

        public void FailSubsequentReads() => _failAfterFirstRead = true;

        public ClipboardReadResult TryRead()
        {
            _readCount++;
            if (NextResult is not null)
            {
                var next = NextResult;
                NextResult = null;
                return next;
            }

            if (_failAfterFirstRead && _readCount > 1)
            {
                return ClipboardReadResult.Failure("Clipboard is temporarily locked.");
            }

            return ClipboardReadResult.Ok(Version, Text);
        }
    }

    private sealed class FakeClipboardCopySender : ICopyCommandSender
    {
        private readonly Action _onSend;

        public FakeClipboardCopySender(Action onSend)
        {
            _onSend = onSend;
        }

        public CopyCommandSendResult Result { get; set; } = CopyCommandSendResult.Ok();

        public int SendCount { get; private set; }

        public CopyCommandSendResult SendCopy()
        {
            SendCount++;
            if (Result.Success)
            {
                _onSend();
            }

            return Result;
        }
    }
}
