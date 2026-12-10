using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace Offline2FA
{
    static class SelfTest
    {
        static int failures;

        static void Check(bool condition, string name)
        {
            Console.WriteLine((condition ? "  PASS  " : "  FAIL  ") + name);
            if (!condition) failures++;
        }

        static bool Throws<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T) { return true; }
            catch (Exception) { return false; }
            return false;
        }

        const string UriLink = "otpauth://totp/Example:alice@google.com?secret=JBSWY3DPEHPK3PXP&issuer=Example";
        const string ExportLink = "otpauth-migration://offline?data=CjEKCkhlbGxvId6tvu8SGEV4YW1wbGU6YWxpY2VAZ29vZ2xlLmNvbRoHRXhhbXBsZSABKAEwAhABGAEgAA%3D%3D";

        // Made by a reference encoder: version 5, error correction M.
        static readonly string[] UriCode =
        {
            "#######.#.#..##.#.#......###..#######",
            "#.....#.#...#.###..##.#..#....#.....#",
            "#.###.#.#.#######.##.########.#.###.#",
            "#.###.#..##.#.#.##..##..##..#.#.###.#",
            "#.###.#.###..#.##.##.#...#.##.#.###.#",
            "#.....#...##..#.##..#..#.#....#.....#",
            "#######.#.#.#.#.#.#.#.#.#.#.#.#######",
            "..........#.###...#...#.##.##........",
            "#..######.#####.##.##........#..#.###",
            "...#.#..##..##....##.###.#...#######.",
            "...#.##.###......#...#.#..##...#....#",
            "#.##...##.####.#.#..#...#...#..#.####",
            "......#..##.##..#.#.#..##...####....#",
            ".###.#...#.###.##.#....#.###...##....",
            ".#######.###.#.#...###..#..##..######",
            ".#..##.####...###..#...##...###..##..",
            "..##..#.####...######.#....#.########",
            "..#.##..##.#.##.#.###.....#....#.##..",
            "##.##.##.#.#.###...#..##.###.....##.#",
            ".#.#....#.##.#....###.#.##..##.##..#.",
            ".#....#.###...##.#.#...#..##.##.#..#.",
            "##.....###...###..##..###.##.#..#.##.",
            "#.#.####.####..####....#..##.##.#...#",
            ".#..##...##..#.#.####.##........###..",
            ".#..#.###..####.###.#.####.##.#.#..##",
            "#.#.##...#...#..#.#...##....#.#.###..",
            "##..#######.##..####.#..#########.###",
            "#.####.##.##.###....#..#....#.#.###..",
            "#..##.#.........#..#######.#######...",
            "........####.####.#####..####...####.",
            "#######.##..#..#...#.#.####.#.#.#.#.#",
            "#.....#.#...###.###...#..####...##.##",
            "#.###.#.##.#.......###.##########..##",
            "#.###.#.####....####..###..#.##.....#",
            "#.###.#..#.#.#.##....#.##.#.##.####.#",
            "#.....#...#.##..##..#.###..##.#..####",
            "#######.#.##.####..##..##...###.###.#",
        };

        // Made by a reference encoder: version 9, error correction Q.
        static readonly string[] ExportCode =
        {
            "#######.........#.##..#..#.##.#.####..###.#...#######",
            "#.....#.#..#####..#.###..#.#....###.##..####..#.....#",
            "#.###.#..#..#..#.####...###..#.#.#.#...#...#..#.###.#",
            "#.###.#.#.#.#.....#........#...##.#.#..####.#.#.###.#",
            "#.###.#.##.#######.##.#.#####...#.....##..#...#.###.#",
            "#.....#..#.##.#.#.#.#.###...###.#...####.##...#.....#",
            "#######.#.#.#.#.#.#.#.#.#.#.#.#.#.#.#.#.#.#.#.#######",
            "........#.##..##.####..##...#.#....#..#.#............",
            ".#.####.#.#...####.....######..#.#.####.##..###.##.#.",
            "..##...##....#.#####..##.#.####..###.###############.",
            ".####.#.#.###...#.#..###..#.#....#..#.#.######.##..#.",
            ".#.#.#.###...#.#.#.###.#.#...##...#...#.####..####.##",
            "#.######..###..#....###....###..#.#######.......#..##",
            "..#..#..#.#.###..#.#.#..#.#..###...##.#..#####.##.#.#",
            "#.#..##....##..#.#..###...#.##.#..###..##.#..###....#",
            "###..#.#.##.#..####.#..###.#.##...##..#.#.###.###.##.",
            "#...#.#..#.#.##.######.####.#..####.###..##.##..##..#",
            "##..##..#.##....#...#.##.#.#..##.##..#.#..##.##.###..",
            "#.##.##.#.#..##..##..##.##...###.#..##..#.#..#.#.##.#",
            ".#.....##..###.##.#...#..####.#..##.#.....##.###..##.",
            "#.#..####.#.##.###...##..##.###....#.##.#..##..###.#.",
            "##.##..#.#....###.#.##.#....#.#####..#.#.####.#.....#",
            "#.#.#.##.#..#..#...#.###...##.#.###...#.#.#..##.#....",
            "..##...#..#.##..##.#.#..##...#..#..#########...#.#.##",
            "..#######.##.......###.######...###.#.#.#.#.#####.###",
            "##..#...##.#.##.####..###...##.###.##.#.###.#...####.",
            "...##.#.#####...######.##.#.##......#####.#.#.#.#...#",
            "###.#...#...###.######..#...#..##.#....##.#.#...#.##.",
            "#..######.####.#....#.########..#...###.....#####..#.",
            "####....###..####.#.#..#.#######.#####.##.#.....###..",
            "#.###.###.####.########..#.#..###..#.#..###...#.....#",
            "..#.....##.####..##.#.####.######.##....####....#.#..",
            ".#######.#.#####..##..#.#.#.......#.##..#.##..#...##.",
            ".#.#.#..#####..###..#####.####.####..###.##.###.##.##",
            ".#######.#.#.##.#.##.#.#.#......#.##...###.###.#.....",
            "#..###..##..###....##.#..#..####....##....#.##.#...#.",
            "...#..#.#.##..###.####.#.##..#..###.###.##.#..#.....#",
            "#.#.....#....##..#####.#.##..#.#.#.##.#.####.####..##",
            "#...#.#####.##...#..#.###.#.##.#.#......#..#..#.#..##",
            "..####..#.###..#..####...#..#.#####.#.#...##.#.####.#",
            "#...####.#.##..##....#.#.#..#####.#.####......#...#..",
            "####.#....#.#######..##...#.....####.#..#.###..###...",
            "##.####.#.#.#.###.......##..##..#####.##.#....#.###.#",
            ".##.....##.#.#...#.###.#..###.##.##..##..##..####.#..",
            "...#..##..#.#.#.#...##..######...#.#######.######.#.#",
            "........#....##...#.#..##...#..#.#...##.#####...###..",
            "#######..#.##....#...#..#.#.#..###...##..##.#.#.#....",
            "#.....#.#.#...#..#.#..#.#...#.#...##..##.#..#...##.##",
            "#.###.#.#.##....##.##..########.#.#.###.#.#######.##.",
            "#.###.#.#...##..#.#..######.####.#.##.##..##....#..##",
            "#.###.#..###.#.#.####.#...#..#.......#..##.#.#.###..#",
            "#.....#.##.#.#####.#.####.##.#...####.#...#.####.##.#",
            "#######..##..####.##....###.##.###.####..#.###.##....",
        };

        sealed class QrPlacement
        {
            public string[] Modules;
            public int Scale, Left, Top;
            public double Angle;
        }

        static QrPlacement Placed(string[] modules, int scale, double angle, int left, int top)
        {
            return new QrPlacement { Modules = modules, Scale = scale, Angle = angle, Left = left, Top = top };
        }

        /// <summary>Flips a 4x4 patch of modules in the middle of the code (a smudge or sticker).</summary>
        static string[] Damaged(string[] modules)
        {
            var result = (string[])modules.Clone();
            int c = modules.Length / 2 + 3;
            for (int y = c; y < c + 4; y++)
            {
                char[] row = result[y].ToCharArray();
                for (int x = c; x < c + 4; x++) row[x] = row[x] == '#' ? '.' : '#';
                result[y] = new string(row);
            }
            return result;
        }

        /// <summary>Draws codes (with a 4-module quiet zone) into a grayscale image, rotated about their centers.</summary>
        static byte[] Render(QrPlacement[] codes, int width, int height, bool invert)
        {
            var gray = new byte[width * height];
            for (int i = 0; i < gray.Length; i++) gray[i] = 255;
            foreach (QrPlacement code in codes)
            {
                int n = code.Modules.Length;
                double size = (n + 8) * code.Scale;
                double cx = code.Left + size / 2, cy = code.Top + size / 2;
                double cos = Math.Cos(code.Angle * Math.PI / 180), sin = Math.Sin(code.Angle * Math.PI / 180);
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        double dx = x + 0.5 - cx, dy = y + 0.5 - cy;
                        double u = cos * dx + sin * dy + size / 2, v = -sin * dx + cos * dy + size / 2;
                        if (u < 0 || v < 0 || u >= size || v >= size) continue;
                        int mx = (int)(u / code.Scale) - 4, my = (int)(v / code.Scale) - 4;
                        bool dark = mx >= 0 && my >= 0 && mx < n && my < n && code.Modules[my][mx] == '#';
                        gray[y * width + x] = (byte)(dark ? 0 : 255);
                    }
            }
            if (invert)
                for (int i = 0; i < gray.Length; i++) gray[i] = (byte)(255 - gray[i]);
            return gray;
        }

        static void CheckQr(QrPlacement[] codes, int width, int height, bool invert, string[] expected, string name)
        {
            List<string> found = QrDecoder.Decode(Render(codes, width, height, invert), width, height);
            bool ok = found.Count == expected.Length;
            foreach (string text in expected) if (!found.Contains(text)) ok = false;
            Check(ok, name);
        }

        static int Main()
        {
            Console.WriteLine("TOTP (RFC 6238 test vectors)");
            byte[] key1 = Encoding.ASCII.GetBytes("12345678901234567890");
            byte[] key256 = Encoding.ASCII.GetBytes("12345678901234567890123456789012");
            byte[] key512 = Encoding.ASCII.GetBytes("1234567890123456789012345678901234567890123456789012345678901234");
            long[] times = { 59, 1111111109, 1111111111, 1234567890, 2000000000, 20000000000 };
            string[] sha1 = { "94287082", "07081804", "14050471", "89005924", "69279037", "65353130" };
            string[] sha256 = { "46119246", "68084774", "67062674", "91819424", "90698825", "77737706" };
            string[] sha512 = { "90693936", "25091201", "99943326", "93441116", "38618901", "47863826" };
            for (int i = 0; i < times.Length; i++)
            {
                Check(Totp.Generate(key1, times[i], 30, 8, "SHA1") == sha1[i], "SHA1   T=" + times[i]);
                Check(Totp.Generate(key256, times[i], 30, 8, "SHA256") == sha256[i], "SHA256 T=" + times[i]);
                Check(Totp.Generate(key512, times[i], 30, 8, "SHA512") == sha512[i], "SHA512 T=" + times[i]);
            }
            Check(Totp.Generate(key1, 59, 30, 6, "SHA1") == "287082", "6-digit truncation");
            Check(Totp.Format("287082") == "287 082" && Totp.Format("94287082") == "9428 7082", "code formatting");

            Console.WriteLine("Base32");
            Check(Encoding.ASCII.GetString(Base32.Decode("MZXW6YTBOI")) == "foobar", "decode foobar");
            Check(Encoding.ASCII.GetString(Base32.Decode("mzxw 6ytb-oi======")) == "foobar", "lowercase, spaces, dashes, padding");
            Check(Throws<FormatException>(delegate { Base32.Decode("ABC1DEFG"); }), "rejects invalid characters");
            Check(Throws<FormatException>(delegate { Base32.Decode("   "); }), "rejects empty key");

            Console.WriteLine("otpauth:// links");
            OtpAuthInfo info;
            string error;
            bool parsed = OtpAuthUri.TryParse("otpauth://totp/ACME%20Co:john.doe@email.com?secret=HXDMVJECJJWSRB3HWIZR4IFUGFTMXBOZ&issuer=ACME%20Co&algorithm=SHA256&digits=8&period=60", out info, out error);
            Check(parsed && info.Issuer == "ACME Co" && info.Name == "john.doe@email.com"
                && info.Secret == "HXDMVJECJJWSRB3HWIZR4IFUGFTMXBOZ" && info.Digits == 8 && info.Period == 60 && info.Algorithm == "SHA256",
                "full link");
            parsed = OtpAuthUri.TryParse("otpauth://totp/alice?secret=JBSWY3DPEHPK3PXP", out info, out error);
            Check(parsed && info.Name == "alice" && info.Issuer == null && info.Digits == 6 && info.Period == 30 && info.Algorithm == "SHA1", "minimal link uses defaults");
            Check(!OtpAuthUri.TryParse("otpauth://hotp/x?secret=JBSWY3DPEHPK3PXP&counter=1", out info, out error), "rejects HOTP links");
            Check(!OtpAuthUri.TryParse("otpauth://totp/x?issuer=y", out info, out error), "rejects link without secret");

            Console.WriteLine("Base32 encoding");
            Check(Base32.Encode(Encoding.ASCII.GetBytes("foobar")) == "MZXW6YTBOI", "encode foobar");
            Check(Base32.Encode(Base32.Decode("JBSWY3DPEHPK3PXP")) == "JBSWY3DPEHPK3PXP", "round trip");

            Console.WriteLine("otpauth-migration:// links (Google Authenticator export)");
            MigrationBatch batch;
            parsed = OtpMigration.TryParse(ExportLink, out batch, out error);
            Check(parsed && batch.Accounts.Count == 1 && batch.Accounts[0].Issuer == "Example" && batch.Accounts[0].Name == "alice@google.com"
                && batch.Accounts[0].Secret == "JBSWY3DPEHPK3PXP" && batch.Accounts[0].Digits == 6 && batch.Accounts[0].Algorithm == "SHA1",
                "published sample export");
            parsed = OtpMigration.TryParse("otpauth-migration://offline?data=CjUKFDEyMzQ1Njc4OTAxMjM0NTY3ODkwEg9HaXRIdWI6bWVAeC5jb20aBkdpdEh1YiABKAEwAgoZCgphYmNkZWZnaGlqEgNib2IaACACKAIwAgocCgV6enp6ehIHQ291bnRlchoEQmFuayABKAEwARABGAIgASi5YA%3D%3D", out batch, out error);
            Check(parsed && batch.Accounts.Count == 2 && batch.Skipped.Count == 1 && batch.BatchIndex == 1 && batch.BatchSize == 2
                && batch.Accounts[0].Issuer == "GitHub" && batch.Accounts[0].Name == "me@x.com" && batch.Accounts[0].Secret == "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ"
                && batch.Accounts[1].Algorithm == "SHA256" && batch.Accounts[1].Digits == 8,
                "several accounts, SHA256 and 8 digits, HOTP skipped, batch 2 of 2");
            Check(OtpMigration.TryParse(ExportLink.Replace("%3D%3D", ""), out batch, out error) && batch.Accounts.Count == 1, "missing base64 padding");
            Check(!OtpMigration.TryParse("otpauth-migration://offline?data=CjEKCkhl", out batch, out error), "rejects truncated data");
            Check(!OtpMigration.TryParse("otpauth-migration://offline?data=%%%", out batch, out error), "rejects invalid base64");

            Console.WriteLine("QR codes");
            CheckQr(new[] { Placed(UriCode, 4, 0, 40, 30) }, 400, 300, false, new[] { UriLink }, "plain code");
            CheckQr(new[] { Placed(UriCode, 2, 0, 20, 20) }, 160, 160, false, new[] { UriLink }, "small code (2 pixels per module)");
            CheckQr(new[] { Placed(ExportCode, 4, 25, 60, 60) }, 420, 420, false, new[] { ExportLink }, "rotated 25 degrees, version 9");
            CheckQr(new[] { Placed(ExportCode, 3, 180, 50, 50) }, 300, 300, false, new[] { ExportLink }, "upside down");
            CheckQr(new[] { Placed(UriCode, 4, 0, 40, 30) }, 400, 300, true, new[] { UriLink }, "light code on a dark background");
            CheckQr(new[] { Placed(UriCode, 3, 0, 60, 80), Placed(ExportCode, 3, 0, 500, 60) }, 900, 420, false,
                new[] { UriLink, ExportLink }, "two codes on one screen");
            CheckQr(new[] { Placed(Damaged(ExportCode), 4, 0, 30, 30) }, 300, 300, false, new[] { ExportLink }, "damaged code repaired by error correction");
            CheckQr(new QrPlacement[0], 300, 200, false, new string[0], "no code in a blank image");
            var noise = new byte[320 * 240];
            new Random(7).NextBytes(noise);
            Check(QrDecoder.Decode(noise, 320, 240).Count == 0, "no code in random noise");
            List<string> scanned = QrDecoder.Decode(Render(new[] { Placed(ExportCode, 3, 10, 40, 40) }, 300, 300, false), 300, 300);
            Check(scanned.Count == 1 && OtpMigration.TryParse(scanned[0], out batch, out error) && batch.Accounts[0].Secret == "JBSWY3DPEHPK3PXP",
                "scanned export code gives the account");

            Console.WriteLine("Key derivation");
            byte[] pwd = Encoding.UTF8.GetBytes("password");
            byte[] salt = Encoding.UTF8.GetBytes("saltsaltsaltsalt");
            Check(Convert.ToBase64String(Vault.Pbkdf2Native(pwd, salt, 1000, 32)) == Convert.ToBase64String(Vault.Pbkdf2Managed(pwd, salt, 1000, 32)),
                "native PBKDF2 matches managed implementation");
            var sw = Stopwatch.StartNew();
            Vault.Pbkdf2(pwd, salt, Vault.DefaultIterations, 32);
            Console.WriteLine("  info  " + Vault.DefaultIterations + " iterations took " + sw.ElapsedMilliseconds + " ms");

            Console.WriteLine("Vault");
            string dir = Path.Combine(Path.GetTempPath(), "offline2fa-test-" + Guid.NewGuid().ToString("N"));
            Vault.SetVaultPath(Path.Combine(dir, "vault.dat"));
            try
            {
                Vault vault = Vault.Create("correct horse");
                vault.Data.Accounts.Add(new Account { Id = "1", Issuer = "Test", Name = "me", Secret = "JBSWY3DPEHPK3PXP", Digits = 6, Period = 30, Algorithm = "SHA1", Created = Stamp.Now() });
                vault.Log("Account added", vault.Data.Accounts[0], null);
                vault.Save();
                vault.Close();

                string raw = File.ReadAllText(Vault.VaultPath);
                Check(!raw.Contains("JBSWY3DPEHPK3PXP") && !raw.Contains("Test"), "file contains no plaintext secrets or names");
                Check(Throws<WrongPasswordException>(delegate { Vault.Open("wrong password"); }), "wrong password rejected");

                vault = Vault.Open("correct horse");
                Check(vault.Data.Accounts.Count == 1 && vault.Data.Accounts[0].Secret == "JBSWY3DPEHPK3PXP", "accounts survive round trip");
                Check(vault.Data.History.Count == 2 && vault.Data.History[1].AccountName == "Test (me)", "history survives round trip");
                Check(vault.CheckPassword("correct horse") && !vault.CheckPassword("nope"), "CheckPassword");

                vault.ChangePassword("new password 123");
                vault.Close();
                Check(Throws<WrongPasswordException>(delegate { Vault.Open("correct horse"); }), "old password rejected after change");
                Check(Throws<WrongPasswordException>(delegate { Vault.Open("correct horse", Vault.BackupPath); }), "backup copy does not accept old password");
                vault = Vault.Open("new password 123");
                Check(vault.Data.Accounts.Count == 1 && vault.Data.History[vault.Data.History.Count - 1].Action == "Master password changed", "new password opens vault");

                string oldPath = Vault.VaultPath;
                string movedPath = Path.Combine(dir, "moved folder", "my 2fa.vault");
                vault.MoveTo(movedPath);
                Check(Vault.VaultPath == movedPath && File.Exists(movedPath) && !File.Exists(oldPath) && !File.Exists(oldPath + ".bak"),
                    "MoveTo writes the new file and removes the old ones");
                Check(Throws<IOException>(delegate { vault.MoveTo(movedPath + ".other"); File.WriteAllText(movedPath, "x"); vault.MoveTo(movedPath); }),
                    "MoveTo refuses to overwrite an existing file");
                vault.Close();
                Check(Vault.VaultPath == movedPath + ".other" && Vault.Open("new password 123").Data.History.Exists(h => h.Action == "Vault file moved"),
                    "moved vault opens and logs the move");

                VaultFile file = Vault.FromJson<VaultFile>(File.ReadAllBytes(Vault.VaultPath));
                byte[] data = Convert.FromBase64String(file.Data);
                data[data.Length / 2] ^= 1;
                file.Data = Convert.ToBase64String(data);
                File.WriteAllBytes(Vault.VaultPath, Vault.ToJson(file));
                Check(Throws<WrongPasswordException>(delegate { Vault.Open("new password 123"); }), "tampered vault is rejected");

                File.WriteAllText(Vault.VaultPath, "garbage");
                Check(Throws<InvalidDataException>(delegate { Vault.Open("new password 123"); }), "corrupt file reported as damaged");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }

            Console.WriteLine(failures == 0 ? "All tests passed." : failures + " test(s) FAILED.");
            return failures == 0 ? 0 : 1;
        }
    }
}
