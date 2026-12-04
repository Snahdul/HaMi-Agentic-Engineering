using HaMi.Agentic.Application;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HaMi.Agentic.Application.Tests;

[TestClass]
[TestCategory("Contract")]
[TestCategory("Unit")]
public sealed class InputReceiverTests
{
    [TestMethod]
    [Description("Receiving text preserves every character, including empty input and whitespace, and consumes the reader to EOF.")]
    [DataRow("Hallo HaMi", 10)]
    [DataRow("", 0)]
    [DataRow("  \t  ", 5)]
    [DataRow("  Erste Zeile\r\nZweite Zeile\nÄöü 😀  ", 64)]
    public async Task Receive_PreservesInputText(string expected, int limit)
    {
        using var input = new StringReader(expected);

        var actual = await new InputReceiver().ReceiveAsync(input, limit, CancellationToken.None);

        Assert.AreEqual(new TextReceived(expected), Match(actual));
        Assert.AreEqual(-1, input.Peek());
    }

    [TestMethod]
    [Description("A missing reader produces InvalidInput.")]
    public async Task Receive_NullReader_ReturnsInvalidInput()
    {
        var actual = await new InputReceiver().ReceiveAsync(null, 10, CancellationToken.None);

        Assert.AreEqual(new InvalidInput(), Match(actual));
    }

    [TestMethod]
    [Description("A negative character limit produces InvalidInput without reading or disposing the caller-owned reader.")]
    public async Task Receive_NegativeLimit_DoesNotRead()
    {
        using var input = new ProbeReader("abc");

        var actual = await new InputReceiver().ReceiveAsync(input, -1, CancellationToken.None);

        Assert.AreEqual(new InvalidInput(), Match(actual));
        Assert.AreEqual(0, input.ReadCalls);
        Assert.IsFalse(input.IsDisposed);
    }

    [TestMethod]
    [Description("Receiving starts at the current reader position and consumes the remaining text to EOF.")]
    public async Task Receive_ReadsFromCurrentPosition()
    {
        using var input = new StringReader("AB");
        Assert.AreEqual((int)'A', input.Read());

        var actual = await new InputReceiver().ReceiveAsync(input, 1, CancellationToken.None);

        Assert.AreEqual(new TextReceived("B"), Match(actual));
        Assert.AreEqual(-1, input.Peek());
    }

    [TestMethod]
    [Description("Short reads are combined into the complete text without disposing the caller-owned reader.")]
    public async Task Receive_CombinesShortReads()
    {
        using var input = new ProbeReader("abcdef", 2);

        var actual = await new InputReceiver().ReceiveAsync(input, 6, CancellationToken.None);

        Assert.AreEqual(new TextReceived("abcdef"), Match(actual));
        Assert.AreEqual(6, input.CharactersRead);
        Assert.IsFalse(input.IsDisposed);
    }

    [TestMethod]
    [Description("Exceeding the character limit produces InputLimitExceeded after reading only the first excess character, without disposing the reader.")]
    [DataRow(0)]
    [DataRow(3)]
    public async Task Receive_StopsAtFirstExcessCharacter(int limit)
    {
        using var input = new ProbeReader("abcdefghij", 2);

        var actual = await new InputReceiver().ReceiveAsync(input, limit, CancellationToken.None);

        Assert.AreEqual(new InputLimitExceeded(), Match(actual));
        Assert.AreEqual(limit + 1, input.CharactersRead);
        Assert.IsFalse(input.IsDisposed);
    }

    [TestMethod]
    [Description("An already cancelled operation produces InputCancelled without reading or disposing the reader.")]
    public async Task Receive_AlreadyCancelled_DoesNotRead()
    {
        using var input = new ProbeReader("abc");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var actual = await new InputReceiver().ReceiveAsync(input, 3, cancellation.Token);

        Assert.AreEqual(new InputCancelled(), Match(actual));
        Assert.AreEqual(0, input.ReadCalls);
        Assert.IsFalse(input.IsDisposed);
    }

    [TestMethod]
    [Description("Cancellation during a read produces InputCancelled whether the reader signals cancellation or returns a character, without disposing the reader.")]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Receive_CancelledDuringRead_ReturnsCancelled(bool throwCancellation)
    {
        using var cancellation = new CancellationTokenSource();
        using var input = new CallbackReader((buffer, token) =>
        {
            cancellation.Cancel();
            if (throwCancellation)
            {
                return ValueTask.FromCanceled<int>(token);
            }

            buffer.Span[0] = 'a';
            return ValueTask.FromResult(1);
        });

        var actual = await new InputReceiver().ReceiveAsync(input, 3, cancellation.Token);

        Assert.AreEqual(new InputCancelled(), Match(actual));
        Assert.AreEqual(cancellation.Token, input.ObservedToken);
        Assert.AreEqual(1, input.ReadCalls);
        Assert.IsFalse(input.IsDisposed);
    }

    [TestMethod]
    [Description("A disposed reader produces ReadFailed.")]
    public async Task Receive_DisposedReader_ReturnsReadFailed()
    {
        var input = new StringReader("Hallo");
        input.Dispose();

        var actual = await new InputReceiver().ReceiveAsync(input, 10, CancellationToken.None);

        Assert.AreEqual(new ReadFailed(), Match(actual));
    }

    [TestMethod]
    [Description("Reader failures, including cancellation unrelated to the supplied token, produce ReadFailed without disposing the reader.")]
    [DataRow("io")]
    [DataRow("other")]
    [DataRow("foreign-cancellation")]
    public async Task Receive_ReaderFailure_ReturnsReadFailed(string failure)
    {
        Exception exception = failure switch
        {
            "io" => new IOException("Read failed"),
            "other" => new InvalidOperationException("Read failed"),
            "foreign-cancellation" => new OperationCanceledException(),
            _ => throw new ArgumentOutOfRangeException(nameof(failure))
        };
        using var input = new CallbackReader((_, _) => ValueTask.FromException<int>(exception));

        var actual = await new InputReceiver().ReceiveAsync(input, 10, CancellationToken.None);

        Assert.AreEqual(new ReadFailed(), Match(actual));
        Assert.AreEqual(1, input.ReadCalls);
        Assert.IsFalse(input.IsDisposed);
    }

    [TestMethod]
    [Description("A reader reporting an invalid character count produces ReadFailed without further reads or disposal.")]
    [DataRow(-1)]
    [DataRow(100)]
    public async Task Receive_InvalidReadCount_ReturnsReadFailed(int count)
    {
        using var input = new CallbackReader((_, _) => ValueTask.FromResult(count));

        var actual = await new InputReceiver().ReceiveAsync(input, 3, CancellationToken.None);

        Assert.AreEqual(new ReadFailed(), Match(actual));
        Assert.AreEqual(1, input.ReadCalls);
        Assert.IsFalse(input.IsDisposed);
    }

    private static object Match(InputReceiveResult result) => result switch
    {
        TextReceived value => value,
        InvalidInput value => value,
        ReadFailed value => value,
        InputLimitExceeded value => value,
        InputCancelled value => value
    };

    private sealed class ProbeReader(string text, int chunkSize = int.MaxValue) : TextReader
    {
        public int CharactersRead { get; private set; }

        public int ReadCalls { get; private set; }

        public bool IsDisposed { get; private set; }

        public override ValueTask<int> ReadAsync(
            Memory<char> buffer,
            CancellationToken cancellationToken = default)
        {
            ReadCalls++;
            var count = Math.Min(Math.Min(buffer.Length, chunkSize), text.Length - CharactersRead);
            text.AsSpan(CharactersRead, count).CopyTo(buffer.Span);
            CharactersRead += count;
            return ValueTask.FromResult(count);
        }

        public override string ReadToEnd()
        {
            ReadCalls++;
            var remaining = text[CharactersRead..];
            CharactersRead = text.Length;
            return remaining;
        }

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class CallbackReader(
        Func<Memory<char>, CancellationToken, ValueTask<int>> read) : TextReader
    {
        public int ReadCalls { get; private set; }

        public CancellationToken ObservedToken { get; private set; }

        public bool IsDisposed { get; private set; }

        public override ValueTask<int> ReadAsync(
            Memory<char> buffer,
            CancellationToken cancellationToken = default)
        {
            ReadCalls++;
            ObservedToken = cancellationToken;
            return read(buffer, cancellationToken);
        }

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }
}
