using System.Text;

namespace SmkDoc.Infrastructure.Rendering;

public static class ThaiBahtTextFormatter
{
    private static readonly string[] Digits = ["ศูนย์", "หนึ่ง", "สอง", "สาม", "สี่", "ห้า", "หก", "เจ็ด", "แปด", "เก้า"];
    private static readonly string[] Positions = [string.Empty, "สิบ", "ร้อย", "พัน", "หมื่น", "แสน"];

    public static string Format(decimal amount)
    {
        var rounded = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (rounded == 0m)
        {
            return "ศูนย์บาทถ้วน";
        }

        var sb = new StringBuilder();
        if (rounded < 0m)
        {
            sb.Append("ลบ");
            rounded = Math.Abs(rounded);
        }

        var baht = (long)Math.Truncate(rounded);
        var satang = (int)Math.Round((rounded - baht) * 100m, 0, MidpointRounding.AwayFromZero);

        if (baht > 0)
        {
            sb.Append(ConvertInteger(baht));
            sb.Append("บาท");
        }

        if (satang == 0)
        {
            sb.Append("ถ้วน");
        }
        else
        {
            sb.Append(ConvertInteger(satang));
            sb.Append("สตางค์");
        }

        return sb.ToString();
    }

    private static string ConvertInteger(long value)
    {
        if (value == 0)
        {
            return Digits[0];
        }

        var segments = new Stack<string>();
        var remaining = value;
        while (remaining > 0)
        {
            var chunk = (int)(remaining % 1_000_000);
            remaining /= 1_000_000;
            var chunkText = ConvertUnderMillion(chunk, remaining > 0);
            segments.Push(chunkText);
        }

        var sb = new StringBuilder();
        var count = segments.Count;
        var index = 0;
        while (segments.Count > 0)
        {
            var part = segments.Pop();
            if (!string.IsNullOrEmpty(part))
            {
                sb.Append(part);
            }

            if (index < count - 1)
            {
                sb.Append("ล้าน");
            }

            index++;
        }

        return sb.ToString();
    }

    private static string ConvertUnderMillion(int chunk, bool hasHigherMillion)
    {
        if (chunk == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        var digits = new int[6];
        var temp = chunk;
        for (var i = 0; i < 6; i++)
        {
            digits[i] = temp % 10;
            temp /= 10;
        }

        for (var pos = 5; pos >= 0; pos--)
        {
            var d = digits[pos];
            if (d == 0)
            {
                continue;
            }

            AppendDigitAtPosition(sb, d, pos, chunk >= 10 || hasHigherMillion);
        }

        return sb.ToString();
    }

    private static void AppendDigitAtPosition(StringBuilder sb, int digit, int pos, bool hasHigherDigits)
    {
        if (pos == 1 && digit == 1)
        {
            sb.Append("สิบ");
            return;
        }

        if (pos == 1 && digit == 2)
        {
            sb.Append("ยี่สิบ");
            return;
        }

        if (pos == 0 && digit == 1 && hasHigherDigits)
        {
            sb.Append("เอ็ด");
            return;
        }

        sb.Append(Digits[digit]);
        sb.Append(Positions[pos]);
    }
}
