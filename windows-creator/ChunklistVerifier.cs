using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace UniversalHackintoshCreator
{
    /// <summary>
    /// Native C# port of Acidanthera OpenCorePkg macrecovery.py CNKL chunklist verifier.
    /// Verifies Apple's binary CNKL header, RSA-2048 PKCS#1 v1.5 signature over the chunk table,
    /// and streaming SHA-256 hash of every chunk in BaseSystem.dmg.
    /// </summary>
    internal static class ChunklistVerifier
    {
        private const int HeaderSize = 0x24;      // 36 bytes: <4sIBBBxQQQ
        private const int ChunkEntrySize = 0x24;  // 36 bytes: <I32s
        private const int RsaSignatureSize = 256; // 2048-bit little-endian signature
        private const int Sha256Size = 32;

        // Exact Apple_EFI_ROM_public_key_1 modulus from OpenCorePkg/Utilities/macrecovery/macrecovery.py
        private const string AppleEfiRomModulusHex =
            "C3E748CAD9CD384329E10E25A91E43E1A762FF529ADE578C935BDDF9B13F2179" +
            "D4855E6FC89E9E29CA12517D17DFA1EDCE0BEBF0EA7B461FFE61D94E2BDF72C1" +
            "96F89ACD3536B644064014DAE25A15DB6BB0852ECBD120916318D1CCDEA3C84C" +
            "92ED743FC176D0BACA920D3FCF3158AFF731F88CE0623182A8ED67E650515F75" +
            "745909F07D415F55FC15A35654D118C55A462D37A3ACDA08612F3F3F6571761E" +
            "FCCBCC299AEE99B3A4FD6212CCFFF5EF37A2C334E871191F7E1C31960E010A54" +
            "E86FA3F62E6D6905E1CD57732410A3EB0C6B4DEFDABE9F59BF1618758C751CD5" +
            "6CEF851D1C0EAA1C558E37AC108DA9089863D20E2E7E4BF475EC66FE6B3EFDCF";

        // ASN.1 DigestInfo prefix for SHA-256 (19 bytes)
        private static readonly byte[] Sha256DigestInfoPrefix =
        {
            0x30, 0x31, 0x30, 0x0D, 0x06, 0x09, 0x60, 0x86, 0x48, 0x01,
            0x65, 0x03, 0x04, 0x02, 0x01, 0x05, 0x00, 0x04, 0x20
        };

        private sealed class ChunkEntry
        {
            public uint Size;
            public byte[] Sha256;
        }

        public static void Verify(
            string dmgPath,
            string chunklistPath,
            bool requireAppleRsaSignature = true,
            Action<int, int> onChunkVerified = null)
        {
            if (!File.Exists(chunklistPath))
                throw new FileNotFoundException("No se encontró el archivo chunklist de Apple.", chunklistPath);
            if (!File.Exists(dmgPath))
                throw new FileNotFoundException("No se encontró la imagen BaseSystem.dmg descargada.", dmgPath);

            List<ChunkEntry> chunks = ParseAndVerifyChunklist(chunklistPath, requireAppleRsaSignature, null);

            byte[] buffer = new byte[1024 * 1024]; // 1 MB streaming buffer
            using (var dmg = new FileStream(dmgPath, FileMode.Open, FileAccess.Read, FileShare.Read, buffer.Length))
            {
                for (int i = 0; i < chunks.Count; i++)
                {
                    ChunkEntry entry = chunks[i];
                    long remaining = entry.Size;
                    byte[] actualHash;
                    using (var sha = SHA256.Create())
                    {
                        while (remaining > 0)
                        {
                            int toRead = (int)Math.Min(buffer.Length, remaining);
                            int read = dmg.Read(buffer, 0, toRead);
                            if (read <= 0)
                                throw new InvalidDataException($"Imagen truncada en el bloque {i + 1}/{chunks.Count} (faltan {remaining} bytes).");
                            sha.TransformBlock(buffer, 0, read, null, 0);
                            remaining -= read;
                        }
                        sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                        actualHash = sha.Hash;
                    }

                    if (!BytesEqual(actualHash, entry.Sha256))
                        throw new InvalidDataException($"Error de integridad SHA-256 en el bloque {i + 1}/{chunks.Count} de BaseSystem.dmg.");

                    onChunkVerified?.Invoke(i + 1, chunks.Count);
                }

                if (dmg.Position != dmg.Length)
                    throw new InvalidDataException($"BaseSystem.dmg tiene {dmg.Length - dmg.Position} bytes adicionales fuera del chunklist oficial.");
            }
        }

        private static List<ChunkEntry> ParseAndVerifyChunklist(
            string chunklistPath,
            bool requireAppleRsaSignature,
            byte[] customRsaModulusBigEndian)
        {
            var chunks = new List<ChunkEntry>();
            byte[] tableDigest;

            using (var fs = new FileStream(chunklistPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var sha = SHA256.Create())
            {
                if (fs.Length < HeaderSize)
                    throw new InvalidDataException("El archivo chunklist es demasiado pequeño.");

                byte[] header = ReadExact(fs, HeaderSize);
                sha.TransformBlock(header, 0, header.Length, null, 0);

                string magic = Encoding.ASCII.GetString(header, 0, 4);
                uint headerSize = BitConverter.ToUInt32(header, 4);
                byte fileVersion = header[8];
                byte chunkMethod = header[9];
                byte sigMethod = header[10];
                // header[11] is unused padding byte
                ulong chunkCount = BitConverter.ToUInt64(header, 12);
                ulong chunkOffset = BitConverter.ToUInt64(header, 20);
                ulong sigOffset = BitConverter.ToUInt64(header, 28);

                if (magic != "CNKL")
                    throw new InvalidDataException($"Cabecera CNKL inválida ('{magic}').");
                if (headerSize != HeaderSize)
                    throw new InvalidDataException($"Tamaño de cabecera chunklist inesperado: {headerSize}.");
                if (fileVersion != 1)
                    throw new InvalidDataException($"Versión de chunklist no soportada: {fileVersion}.");
                if (chunkMethod != 1)
                    throw new InvalidDataException($"Método de chunklist no soportado: {chunkMethod}.");
                if (chunkCount == 0 || chunkCount > 1000000UL)
                    throw new InvalidDataException($"Cantidad de bloques chunklist inválida: {chunkCount}.");
                if (chunkOffset != HeaderSize)
                    throw new InvalidDataException($"Offset de bloques chunklist inválido: {chunkOffset}.");

                ulong expectedSigOffset = chunkOffset + (ulong)ChunkEntrySize * chunkCount;
                if (sigOffset != expectedSigOffset)
                    throw new InvalidDataException($"Offset de firma chunklist inválido: {sigOffset} (esperado {expectedSigOffset}).");

                for (ulong i = 0; i < chunkCount; i++)
                {
                    byte[] entryBytes = ReadExact(fs, ChunkEntrySize);
                    sha.TransformBlock(entryBytes, 0, entryBytes.Length, null, 0);

                    uint chunkSize = BitConverter.ToUInt32(entryBytes, 0);
                    byte[] chunkHash = new byte[Sha256Size];
                    Buffer.BlockCopy(entryBytes, 4, chunkHash, 0, Sha256Size);
                    chunks.Add(new ChunkEntry { Size = chunkSize, Sha256 = chunkHash });
                }

                sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                tableDigest = sha.Hash;

                if (sigMethod == 1)
                {
                    byte[] sigLe = ReadExact(fs, RsaSignatureSize);
                    if (fs.Position != fs.Length)
                        throw new InvalidDataException("El archivo chunklist contiene bytes extra después de la firma RSA-2048.");

                    if (requireAppleRsaSignature || customRsaModulusBigEndian != null)
                    {
                        byte[] modBe = customRsaModulusBigEndian ?? HexToBytes(AppleEfiRomModulusHex);
                        if (!VerifyRsa2048Pkcs1Sha256LittleEndian(sigLe, modBe, tableDigest))
                            throw new InvalidDataException("La firma digital RSA-2048 de Apple sobre el chunklist NO es válida.");
                    }
                }
                else if (sigMethod == 2)
                {
                    if (requireAppleRsaSignature)
                        throw new InvalidDataException("El chunklist carece de firma digital RSA-2048 de Apple (signature_method=2).");

                    byte[] expectedDigest = ReadExact(fs, Sha256Size);
                    if (fs.Position != fs.Length)
                        throw new InvalidDataException("El archivo chunklist contiene bytes extra después del resumen SHA-256.");
                    if (!BytesEqual(expectedDigest, tableDigest))
                        throw new InvalidDataException("El resumen SHA-256 de la tabla chunklist no coincide.");
                }
                else
                {
                    throw new InvalidDataException($"Método de firma chunklist no soportado: {sigMethod}.");
                }
            }

            return chunks;
        }

        private static bool VerifyRsa2048Pkcs1Sha256LittleEndian(byte[] sigLe256, byte[] modBe256, byte[] digest32)
        {
            if (sigLe256.Length != RsaSignatureSize || modBe256.Length != RsaSignatureSize || digest32.Length != Sha256Size)
                return false;

            // Convert big-endian modulus -> positive little-endian BigInteger
            byte[] modLe = (byte[])modBe256.Clone();
            Array.Reverse(modLe);
            byte[] modLeUnsigned = new byte[modLe.Length + 1];
            Buffer.BlockCopy(modLe, 0, modLeUnsigned, 0, modLe.Length);
            var modInt = new BigInteger(modLeUnsigned);

            // Apple chunklist stores RSA-2048 signature in little-endian byte order
            byte[] sigLeUnsigned = new byte[sigLe256.Length + 1];
            Buffer.BlockCopy(sigLe256, 0, sigLeUnsigned, 0, sigLe256.Length);
            var sigInt = new BigInteger(sigLeUnsigned);

            BigInteger plain = BigInteger.ModPow(sigInt, new BigInteger(65537), modInt);

            // Expected PKCS#1 v1.5 padded SHA-256 block (256 bytes big-endian):
            // 0x00 0x01 [0xFF * 202] 0x00 [19-byte ASN.1 DigestInfo] [32-byte SHA-256]
            byte[] expectedBe = new byte[RsaSignatureSize];
            expectedBe[0] = 0x00;
            expectedBe[1] = 0x01;
            for (int i = 2; i < 204; i++) expectedBe[i] = 0xFF;
            expectedBe[204] = 0x00;
            Buffer.BlockCopy(Sha256DigestInfoPrefix, 0, expectedBe, 205, Sha256DigestInfoPrefix.Length);
            Buffer.BlockCopy(digest32, 0, expectedBe, 224, Sha256Size);

            // Reverse to little-endian (top byte expectedBe[0] == 0x00 so already non-negative)
            Array.Reverse(expectedBe);
            var expectedInt = new BigInteger(expectedBe);
            return plain == expectedInt;
        }

        private static byte[] ReadExact(Stream s, int count)
        {
            byte[] buf = new byte[count];
            int off = 0;
            while (off < count)
            {
                int r = s.Read(buf, off, count - off);
                if (r <= 0)
                    throw new EndOfStreamException($"Fin inesperado del archivo chunklist (leídos {off}/{count} bytes).");
                off += r;
            }
            return buf;
        }

        private static byte[] HexToBytes(string hex)
        {
            byte[] b = new byte[hex.Length / 2];
            for (int i = 0; i < b.Length; i++)
                b[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
            return b;
        }

        private static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        private static byte[] BuildSyntheticChunklist(byte[] dmgBytes, int chunkSize, byte sigMethod, RSACryptoServiceProvider rsa = null)
        {
            var chunkData = new List<Tuple<uint, byte[]>>();
            using (var sha = SHA256.Create())
            {
                for (int off = 0; off < dmgBytes.Length; off += chunkSize)
                {
                    int len = Math.Min(chunkSize, dmgBytes.Length - off);
                    byte[] h = sha.ComputeHash(dmgBytes, off, len);
                    chunkData.Add(Tuple.Create((uint)len, h));
                }
            }

            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms, Encoding.ASCII, true))
            {
                bw.Write(Encoding.ASCII.GetBytes("CNKL"));
                bw.Write((uint)HeaderSize);
                bw.Write((byte)1); // fileVersion
                bw.Write((byte)1); // chunkMethod
                bw.Write(sigMethod);
                bw.Write((byte)0); // padding
                bw.Write((ulong)chunkData.Count);
                bw.Write((ulong)HeaderSize);
                bw.Write((ulong)(HeaderSize + ChunkEntrySize * chunkData.Count));

                foreach (var c in chunkData)
                {
                    bw.Write(c.Item1);
                    bw.Write(c.Item2);
                }

                byte[] tableBytes = ms.ToArray();
                byte[] digest;
                using (var sha = SHA256.Create())
                    digest = sha.ComputeHash(tableBytes);

                if (sigMethod == 1 && rsa != null)
                {
                    byte[] sigBe = rsa.SignHash(digest, CryptoConfig.MapNameToOID("SHA256"));
                    byte[] sigLe = (byte[])sigBe.Clone();
                    Array.Reverse(sigLe);
                    bw.Write(sigLe);
                }
                else
                {
                    bw.Write(digest);
                }

                return ms.ToArray();
            }
        }

        public static void RunSelfTest(Action<string> log)
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "cnkl-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmpDir);
            try
            {
                // Build deterministic 3-chunk synthetic DMG (100 KB total: 40 KB + 40 KB + 20 KB)
                byte[] dmg = new byte[100 * 1024];
                for (int i = 0; i < dmg.Length; i++) dmg[i] = (byte)((i * 37 + 13) & 0xFF);
                string dmgPath = Path.Combine(tmpDir, "test.dmg");
                string cnkPath = Path.Combine(tmpDir, "test.chunklist");
                File.WriteAllBytes(dmgPath, dmg);

                // 1. Valid sigMethod=2 chunklist must pass when requireAppleRsaSignature=false
                File.WriteAllBytes(cnkPath, BuildSyntheticChunklist(dmg, 40 * 1024, 2));
                int verified = 0;
                Verify(dmgPath, cnkPath, false, (i, total) => { verified = i; });
                if (verified != 3) throw new Exception($"ChunklistVerifier self-test: esperaba 3 chunks, verificó {verified}.");

                // 2. Same sigMethod=2 MUST fail when requireAppleRsaSignature=true
                bool rejectedUnsigned = false;
                try { Verify(dmgPath, cnkPath, true); }
                catch (InvalidDataException) { rejectedUnsigned = true; }
                if (!rejectedUnsigned) throw new Exception("ChunklistVerifier self-test: aceptó chunklist sin firma RSA!");

                // 3. Flip 1 bit in chunk 2 -> MUST fail
                byte[] badDmg = (byte[])dmg.Clone();
                badDmg[50 * 1024] ^= 0x01;
                string badDmgPath = Path.Combine(tmpDir, "bad.dmg");
                File.WriteAllBytes(badDmgPath, badDmg);
                bool rejectedCorrupt = false;
                try { Verify(badDmgPath, cnkPath, false); }
                catch (InvalidDataException) { rejectedCorrupt = true; }
                if (!rejectedCorrupt) throw new Exception("ChunklistVerifier self-test: no detectó corrupción de 1 bit!");

                // 4. Append 1 extra byte -> MUST fail
                byte[] extraDmg = new byte[dmg.Length + 1];
                Buffer.BlockCopy(dmg, 0, extraDmg, 0, dmg.Length);
                extraDmg[dmg.Length] = 0xAA;
                string extraDmgPath = Path.Combine(tmpDir, "extra.dmg");
                File.WriteAllBytes(extraDmgPath, extraDmg);
                bool rejectedExtra = false;
                try { Verify(extraDmgPath, cnkPath, false); }
                catch (InvalidDataException) { rejectedExtra = true; }
                if (!rejectedExtra) throw new Exception("ChunklistVerifier self-test: no detectó byte extra al final de BaseSystem.dmg!");

                // 5. Verify RSA-2048 PKCS#1 v1.5 BigInteger.ModPow math with ephemeral 2048-bit keypair
                using (var rsa = new RSACryptoServiceProvider(2048))
                {
                    var pub = rsa.ExportParameters(false);
                    byte[] rsaCnk = BuildSyntheticChunklist(dmg, 40 * 1024, 1, rsa);
                    string rsaCnkPath = Path.Combine(tmpDir, "rsa.chunklist");
                    File.WriteAllBytes(rsaCnkPath, rsaCnk);

                    var parsed = ParseAndVerifyChunklist(rsaCnkPath, true, pub.Modulus);
                    if (parsed.Count != 3) throw new Exception("ChunklistVerifier RSA self-test: conteo de bloques inválido.");

                    // Wrong modulus MUST fail
                    byte[] wrongMod = (byte[])pub.Modulus.Clone();
                    wrongMod[wrongMod.Length - 1] ^= 0x02;
                    bool rejectedBadSig = false;
                    try { ParseAndVerifyChunklist(rsaCnkPath, true, wrongMod); }
                    catch (InvalidDataException) { rejectedBadSig = true; }
                    if (!rejectedBadSig) throw new Exception("ChunklistVerifier RSA self-test: no rechazó firma con clave equivocada!");
                }

                // 6. Sanity-check Apple public modulus hex decodes to 256 bytes
                if (HexToBytes(AppleEfiRomModulusHex).Length != RsaSignatureSize)
                    throw new Exception("ChunklistVerifier: longitud del módulo RSA-2048 de Apple inválida.");

                log?.Invoke("[PASS] ChunklistVerifier (CNKL header + SHA-256 + corruption/truncation + RSA-2048 PKCS#1 v1.5 ModPow)");
            }
            finally
            {
                try { if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); } catch { }
            }
        }
    }
}
