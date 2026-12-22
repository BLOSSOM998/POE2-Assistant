using System.Security.Cryptography;
using System.Text;

namespace Poe2MapSort.Core.Parsing;

/// <summary>
/// Conservative text normalization. It fixes line endings, width variants and whitespace so
/// that catalog patterns can be written once, but it never converts Simplified/Traditional
/// characters or applies NFKC, which could silently change game text.
/// </summary>
public static class TextNormalizer
{
    public static IReadOnlyList<string> SplitAndNormalizeLines(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var rows = text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n');

        var result = new List<string>(rows.Length);
        foreach (var row in rows)
        {
            var normalized = NormalizeLine(row);
            if (normalized.Length > 0)
            {
                result.Add(normalized);
            }
        }

        return result;
    }

    public static string NormalizeLine(string line)
    {
        ArgumentNullException.ThrowIfNull(line);

        var builder = new StringBuilder(line.Length);
        var previousWasWhitespace = true;

        foreach (var character in line)
        {
            switch (character)
            {
                case '\uFEFF':
                case '\u200B':
                case '\u200C':
                case '\u200D':
                    continue;
                case '\u3000':
                    AppendSpace();
                    continue;
            }

            var normalized = character switch
            {
                >= '\uFF10' and <= '\uFF19' => (char)('0' + (character - '\uFF10')),
                '\uFF0B' => '+',
                '\uFF0D' => '-',
                '\uFF0E' => '.',
                '\uFF05' => '%',
                '\uFF1A' => ':',
                _ => character
            };

            if (char.IsWhiteSpace(normalized))
            {
                AppendSpace();
                continue;
            }

            builder.Append(normalized);
            previousWasWhitespace = false;
        }

        return builder.ToString().TrimEnd();

        void AppendSpace()
        {
            if (!previousWasWhitespace)
            {
                builder.Append(' ');
                previousWasWhitespace = true;
            }
        }
    }

    public static string Fingerprint(IReadOnlyList<string> normalizedLines)
    {
        ArgumentNullException.ThrowIfNull(normalizedLines);

        var canonical = string.Join('\n', normalizedLines);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(hash);
    }
}
