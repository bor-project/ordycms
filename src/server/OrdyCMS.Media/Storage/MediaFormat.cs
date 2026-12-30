using OrdyCMS.Content;

namespace OrdyCMS.Media;

internal static class MediaFormat
{
    internal static string Extension(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || fileName.Length > 255 || fileName[0] == '.'
            || fileName.Trim() != fileName || fileName.Any(char.IsControl)
            || fileName.IndexOfAny(['/', '\\', ':', '"', '<', '>', '|', '?', '*']) >= 0
            || fileName.Any(character => character is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069'))
        {
            throw new ContentRequestException(ContentError.InvalidRequest,
                "Не удалось прочитать имя файла. Переименуйте файл и загрузите его снова.");
        }

        var extension = Path.GetExtension(fileName);
        return extension.ToLowerInvariant();
    }

    internal static (string Kind, string MimeType) Identify(string extension, ReadOnlySpan<byte> header)
    {
        return extension switch
        {
            ".jpg" or ".jpeg" when header is [0xff, 0xd8, 0xff, _, ..] => ("image", "image/jpeg"),
            ".png" when header is [137, 80, 78, 71, 13, 10, 26, 10, ..] && header.Length > 24
                && header[12..].StartsWith("IHDR"u8) => ("image", "image/png"),
            ".gif" when header.Length > 13 && (header.StartsWith("GIF87a"u8)
                || header.StartsWith("GIF89a"u8)) => ("image", "image/gif"),
            ".webp" when Riff(header, "WEBP"u8) && header[12..].StartsWith("VP8"u8) => ("image", "image/webp"),
            ".pdf" when header.Length > 8 && header.StartsWith("%PDF-"u8) => ("document", "application/pdf"),
            ".mp3" when Mp3(header) => ("audio", "audio/mpeg"),
            ".wav" when Riff(header, "WAVE"u8) => ("audio", "audio/wav"),
            ".mp4" when Mp4(header) => ("video", "video/mp4"),
            ".webm" when header is [0x1a, 0x45, 0xdf, 0xa3, ..]
                && header.IndexOf("webm"u8) >= 0 => ("video", "video/webm"),
            _ => throw new ContentRequestException(ContentError.InvalidRequest,
                "Формат файла не поддерживается или не совпадает с расширением. Выберите JPG, PNG, GIF, WebP, PDF, MP3, WAV, MP4 или WebM.")
        };
    }

    private static bool Riff(ReadOnlySpan<byte> header, ReadOnlySpan<byte> format)
    {
        return header.Length >= 16 && header.StartsWith("RIFF"u8) && header[8..].StartsWith(format);
    }

    private static bool Mp3(ReadOnlySpan<byte> header)
    {
        if (header.Length < 10)
        {
            return false;
        }
        if (header.StartsWith("ID3"u8))
        {
            return header[3] is 2 or 3 or 4;
        }
        return header[0] == 0xff && (header[1] & 0xe6) == 0xe2
            && (header[1] & 0x18) != 0x08 && (header[2] & 0xf0) != 0xf0 && (header[2] & 0x0c) != 0x0c;
    }

    private static bool Mp4(ReadOnlySpan<byte> header)
    {
        if (header.Length < 16 || !header[4..].StartsWith("ftyp"u8))
        {
            return false;
        }

        var brand = header[8..12];
        return brand.StartsWith("iso"u8) || brand.StartsWith("mp4"u8) || brand.SequenceEqual("avc1"u8)
            || brand.SequenceEqual("M4V "u8) || brand.SequenceEqual("dash"u8) || brand.SequenceEqual("MSNV"u8);
    }
}
