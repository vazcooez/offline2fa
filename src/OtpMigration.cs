using System;
using System.Collections.Generic;
using System.Text;

namespace Offline2FA
{
    /// <summary>Result of reading an otpauth-migration:// link (Google Authenticator's "Transfer accounts" export).</summary>
    sealed class MigrationBatch
    {
        public readonly List<OtpAuthInfo> Accounts = new List<OtpAuthInfo>();
        /// <summary>Accounts that cannot be used here, with the reason (for example counter-based HOTP).</summary>
        public readonly List<string> Skipped = new List<string>();
        public int BatchIndex;
        public int BatchSize = 1;
    }

    /// <summary>
    /// Parses otpauth-migration://offline?data=... links. The data is base64 of a small protobuf message:
    /// MigrationPayload { repeated OtpParameters otp_parameters = 1; int32 version = 2; int32 batch_size = 3;
    /// int32 batch_index = 4; int32 batch_id = 5; } and OtpParameters { bytes secret = 1; string name = 2;
    /// string issuer = 3; Algorithm algorithm = 4; DigitCount digits = 5; OtpType type = 6; int64 counter = 7; }.
    /// </summary>
    static class OtpMigration
    {
        const string Prefix = "otpauth-migration://";

        public static bool IsUri(string text)
        {
            return text != null && text.Trim().StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);
        }

        public static bool TryParse(string text, out MigrationBatch batch, out string error)
        {
            batch = null;
            error = null;
            if (!IsUri(text)) { error = "Not an otpauth-migration:// link."; return false; }

            string rest = text.Trim().Substring(Prefix.Length);
            int q = rest.IndexOf('?');
            string data = null;
            if (q >= 0)
            {
                foreach (string part in rest.Substring(q + 1).Split('&'))
                {
                    if (part.StartsWith("data=", StringComparison.OrdinalIgnoreCase)) data = part.Substring(5);
                }
            }
            if (string.IsNullOrEmpty(data)) { error = "The export link does not contain any data."; return false; }

            byte[] payload;
            try
            {
                payload = DecodeBase64(data);
            }
            catch (FormatException)
            {
                error = "The export link is damaged (the data is not valid base64). Copy or scan it again.";
                return false;
            }

            var result = new MigrationBatch();
            try
            {
                var reader = new ProtoReader(payload, 0, payload.Length);
                while (!reader.End)
                {
                    int wire;
                    int field = reader.ReadTag(out wire);
                    if (field == 1 && wire == 2)
                    {
                        int start, length;
                        reader.ReadBytesRange(out start, out length);
                        ReadAccount(new ProtoReader(payload, start, length), result);
                    }
                    else if (field == 3 && wire == 0) result.BatchSize = (int)reader.ReadVarint();
                    else if (field == 4 && wire == 0) result.BatchIndex = (int)reader.ReadVarint();
                    else reader.Skip(wire);
                }
            }
            catch (FormatException)
            {
                error = "The export link is damaged. Copy or scan it again.";
                return false;
            }
            finally
            {
                Array.Clear(payload, 0, payload.Length);
            }

            if (result.BatchSize < 1) result.BatchSize = 1;
            if (result.Accounts.Count == 0 && result.Skipped.Count == 0)
            {
                error = "The export link does not contain any accounts.";
                return false;
            }
            batch = result;
            return true;
        }

        static void ReadAccount(ProtoReader reader, MigrationBatch batch)
        {
            byte[] secret = null;
            string name = "", issuer = "";
            long algorithm = 0, digits = 0, type = 0;
            while (!reader.End)
            {
                int wire;
                int field = reader.ReadTag(out wire);
                switch (field * 8 + wire)
                {
                    case 1 * 8 + 2: secret = reader.ReadBytes(); break;
                    case 2 * 8 + 2: name = Encoding.UTF8.GetString(reader.ReadBytes()); break;
                    case 3 * 8 + 2: issuer = Encoding.UTF8.GetString(reader.ReadBytes()); break;
                    case 4 * 8 + 0: algorithm = reader.ReadVarint(); break;
                    case 5 * 8 + 0: digits = reader.ReadVarint(); break;
                    case 6 * 8 + 0: type = reader.ReadVarint(); break;
                    default: reader.Skip(wire); break;
                }
            }

            // Names are often "Issuer:account"; keep just the account part when the issuer is known.
            name = name.Trim();
            issuer = issuer.Trim();
            int colon = name.IndexOf(':');
            if (colon >= 0)
            {
                string prefix = name.Substring(0, colon).Trim();
                if (issuer.Length == 0) issuer = prefix;
                if (prefix.Equals(issuer, StringComparison.OrdinalIgnoreCase)) name = name.Substring(colon + 1).Trim();
            }
            string label = issuer.Length == 0 ? name : name.Length == 0 || name == issuer ? issuer : issuer + " (" + name + ")";
            if (label.Length == 0) label = "Unnamed account";

            if (secret == null || secret.Length == 0) { batch.Skipped.Add(label + ": no secret key"); return; }
            try
            {
                if (type == 1) { batch.Skipped.Add(label + ": counter-based (HOTP) codes are not supported"); return; }
                string alg;
                switch (algorithm)
                {
                    case 0: case 1: alg = "SHA1"; break;
                    case 2: alg = "SHA256"; break;
                    case 3: alg = "SHA512"; break;
                    default: batch.Skipped.Add(label + ": the MD5 algorithm is not supported"); return;
                }
                batch.Accounts.Add(new OtpAuthInfo
                {
                    Secret = Base32.Encode(secret),
                    Issuer = issuer,
                    Name = name,
                    Digits = digits == 2 ? 8 : 6,
                    Period = 30,
                    Algorithm = alg
                });
            }
            finally
            {
                Array.Clear(secret, 0, secret.Length);
            }
        }

        /// <summary>Accepts standard or URL-safe base64, percent-encoded or not, with or without padding.</summary>
        static byte[] DecodeBase64(string value)
        {
            string s;
            try { s = Uri.UnescapeDataString(value); }
            catch (UriFormatException) { s = value; }
            var sb = new StringBuilder(s.Length + 3);
            foreach (char ch in s)
            {
                if (ch == ' ') sb.Append('+');          // a '+' that was turned into a space by URL decoding
                else if (ch == '-') sb.Append('+');
                else if (ch == '_') sb.Append('/');
                else if (ch == '\r' || ch == '\n' || ch == '\t') continue;
                else sb.Append(ch);
            }
            string clean = sb.ToString().TrimEnd('=');
            while (clean.Length % 4 != 0) clean += "=";
            return Convert.FromBase64String(clean);
        }

        sealed class ProtoReader
        {
            readonly byte[] data;
            int position;
            readonly int end;

            public ProtoReader(byte[] data, int start, int length)
            {
                this.data = data;
                position = start;
                end = start + length;
            }

            public bool End
            {
                get { return position >= end; }
            }

            public int ReadTag(out int wire)
            {
                long tag = ReadVarint();
                wire = (int)(tag & 7);
                return (int)(tag >> 3);
            }

            public long ReadVarint()
            {
                long result = 0;
                for (int shift = 0; shift < 64; shift += 7)
                {
                    if (position >= end) throw new FormatException();
                    byte b = data[position++];
                    result |= (long)(b & 0x7F) << shift;
                    if ((b & 0x80) == 0) return result;
                }
                throw new FormatException();
            }

            public void ReadBytesRange(out int start, out int length)
            {
                long len = ReadVarint();
                if (len < 0 || len > end - position) throw new FormatException();
                start = position;
                length = (int)len;
                position += length;
            }

            public byte[] ReadBytes()
            {
                int start, length;
                ReadBytesRange(out start, out length);
                var result = new byte[length];
                Array.Copy(data, start, result, 0, length);
                return result;
            }

            public void Skip(int wire)
            {
                int start, length;
                switch (wire)
                {
                    case 0: ReadVarint(); break;
                    case 1: Advance(8); break;
                    case 2: ReadBytesRange(out start, out length); break;
                    case 5: Advance(4); break;
                    default: throw new FormatException();
                }
            }

            void Advance(int n)
            {
                if (n > end - position) throw new FormatException();
                position += n;
            }
        }
    }
}
