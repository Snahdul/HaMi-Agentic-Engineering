using System.Text;

namespace HaMi.Agentic.Application;

public sealed class InputReceiver
{
    /// <summary>
    /// Reads the remaining text without modification, within the supplied character limit.
    /// </summary>
    /// <param name="input">The text source, owned by the caller.</param>
    /// <param name="maxCharacters">Maximum UTF-16 code units; zero permits only empty text.</param>
    /// <param name="cancellationToken">Cooperative cancellation of the read operation.</param>
    /// <returns>A closed result describing success, invalid input, read failure, limit or cancellation.</returns>
    /// <remarks>
    /// Success requires EOF and returns the complete text. A conforming reader supplies
    /// at most one code unit beyond the limit to distinguish EOF from excess input.
    /// Failure returns no partial text. The receiver never closes or rewinds the source.
    /// The caller must provide exclusive access and a reader that honors cancellation.
    /// </remarks>
    public async Task<InputReceiveResult> ReceiveAsync(
        TextReader? input,
        int maxCharacters,
        CancellationToken cancellationToken)
    {
        if (input is null || maxCharacters < 0)
        {
            return new InvalidInput();
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return new InputCancelled();
        }

        var buffer = new char[Math.Min(4096, Math.Max(1, maxCharacters))];
        var text = new StringBuilder();

        while (true)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return new InputCancelled();
            }

            var remaining = maxCharacters - text.Length;
            var requested = remaining < buffer.Length ? remaining + 1 : buffer.Length;
            int count;

            try
            {
                count = await input.ReadAsync(
                    buffer.AsMemory(0, requested), cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return new InputCancelled();
            }
            catch (Exception)
            {
                // Exceptions from the external reader are represented by the result contract.
                return new ReadFailed();
            }

            if (cancellationToken.IsCancellationRequested)
            {
                return new InputCancelled();
            }

            if (count < 0 || count > requested)
            {
                return new ReadFailed();
            }

            if (count == 0)
            {
                return new TextReceived(text.ToString());
            }

            if (count > remaining)
            {
                return new InputLimitExceeded();
            }

            text.Append(buffer, 0, count);
        }
    }
}
