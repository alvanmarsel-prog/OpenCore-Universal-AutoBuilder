using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace UniversalHackintoshCreator
{
    public sealed class MachineProfile
    {
        public string SchemaVersion { get; set; } = "2.2";
        public string BuildType { get; set; } = "Built on Target PC";
        public string ScannedAt { get; set; } = DateTime.UtcNow.ToString("o");
        public string Manufacturer { get; set; } = "Unknown";
        public string Model { get; set; } = "Unknown";
        public string OemPack { get; set; } = "generic";
        public bool IsLaptop { get; set; } = true;
        public bool IsThinkPadT14Gen2 { get; set; } = false;

        // Live ACPI DSDT scan results (from Windows GetSystemFirmwareTable)
        public bool DsdtScanned { get; set; } = false;
        public bool DsdtHasPc00 { get; set; } = false;
        public bool DsdtHasAwac { get; set; } = false;
        public bool DsdtHasGprw { get; set; } = false;
        public bool DsdtHasPmcr { get; set; } = false;

        // CPU
        public string CpuName { get; set; } = "Unknown CPU";
        public string CpuVendor { get; set; } = "GenuineIntel";
        public int CpuFamily { get; set; } = 6;
        public int CpuModel { get; set; } = 0;
        public int CpuStepping { get; set; } = 0;
        public int CpuCores { get; set; } = 4;
        public int CpuThreads { get; set; } = 8;
        public string CpuGeneration { get; set; } = "unknown";
        public string CpuGenerationLabel { get; set; } = "Desconocido";

        // GPUs
        public bool HasIntelIgpu { get; set; } = false;
        public string IntelIgpuDevId { get; set; } = "";
        public string IntelIgpuName { get; set; } = "";
        public bool HasSupportedAmdDgpu { get; set; } = false;
        public string AmdDgpuDevId { get; set; } = "";
        public string AmdDgpuName { get; set; } = "";
        public bool AmdDgpuNeedsPikera { get; set; } = false;
        public bool HasUnsupportedDgpu { get; set; } = false;
        public string UnsupportedDgpuName { get; set; } = "";
        public bool GraphicsReview { get; set; } = true;
        public bool MultipleIntelAdapters { get; set; }
        public string GraphicsEvidence { get; set; } = "PCI pendiente";
        public string GraphicsDriver { get; set; } = "WhateverGreen";
        public bool RequiresGraphicsRootPatch { get; set; } = false;

        // Audio
        public string AudioCodecId { get; set; } = "";
        public string AudioCodecName { get; set; } = "Genérico HDA";
        public int AudioLayoutId { get; set; } = 11;
        public List<int> AudioLayoutCandidates { get; set; } = new List<int> { 11, 1, 3, 13, 21, 28, 97 };
        public bool HasIntelSstDmic { get; set; } = false;

        // Network
        public string WifiType { get; set; } = "none";
        public string WifiName { get; set; } = "No detectado";
        public string EthernetDriver { get; set; } = "none";
        public string EthernetName { get; set; } = "No detectado";
        public bool HasIntelBluetooth { get; set; } = false;
        public bool HasBroadcomBluetooth { get; set; } = false;

        // Input / Touchpad
        public string TouchpadBus { get; set; } = "ps2"; // i2c_hid, smbus_synaptics, ps2, none
        public string TouchpadDetails { get; set; } = "PS2 estándar";

        // Thunderbolt 4 / USB4
        public bool HasThunderbolt4Nhi { get; set; } = false;
        public List<string> ThunderboltNhiIds { get; set; } = new List<string>();

        // Storage & Card Reader
        public bool HasNvme { get; set; } = false;
        public bool HasSkHynixPc711 { get; set; } = false;
        public string CardReaderType { get; set; } = "none"; // realtek, genesys, none

        // Power / S3
        public bool SupportsS3Sleep { get; set; } = true;
        public bool OnlyModernStandbyS0ix { get; set; } = false;
        public bool IsHpLaptop { get; set; } = false;

        // Computed OpenCore Target
        public string RecommendedSmbios { get; set; } = "MacBookPro16,2";
        public string CompatibilityLevel { get; set; } = "COMPATIBLE"; // COMPATIBLE, WARNING, UNSUPPORTED
        public List<string> Warnings { get; set; } = new List<string>();
        public List<string> Notes { get; set; } = new List<string>();

        public string ToJson()
        {
            var js = new JavaScriptSerializer { MaxJsonLength = 1024 * 1024 };
            return js.Serialize(this);
        }
    }

    internal static class HardwareScanner
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint GetSystemFirmwareTable(
            uint firmwareTableProviderSignature,
            uint firmwareTableID,
            byte[] pFirmwareTableBuffer,
            uint bufferSize);

        // Native macOS AMD GPUs (no NootRX required):
        // Polaris (RX 460-590), Vega (56/64/VII), Navi 10/14 (RX 5500-5700), Navi 21 (6800/6900), Navi 23 (6600/6600 XT)
        // Note: Navi 22 (73DF RX 6700 XT) and Navi 24 (743F RX 6500 XT) are intentionally excluded from native WhateverGreen!
        private static readonly HashSet<string> SupportedAmdPolarisVega = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "67DF", "67EF", "67FF", "699F", "687F", "6863", "66AF" };
        private static readonly HashSet<string> SupportedAmdNavi = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "731F", "7340", "7312", "73BF", "73FF" };
        private static readonly HashSet<string> AmdNeedsNootRxOrSpoof = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "73DF", "73AF", "73EF" };
        private static readonly HashSet<string> ThunderboltNhiIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "9A1B", "9A1D", "9A1F", "9A21", "463E", "466D", "A73E", "A76D", "7EB2", "7EC2", "7EC3", "A833", "A834", "E333", "E334", "E433", "E434" };

        private sealed class CodecEntry
        {
            public string Name;
            public int DefaultLayout;
            public int[] Layouts;
            public Dictionary<string, int[]> BrandLayouts;
        }

        private static readonly Dictionary<string, CodecEntry> AudioCodecDb = new Dictionary<string, CodecEntry>(StringComparer.OrdinalIgnoreCase)
        {
            ["10EC0257"] = new CodecEntry { Name = "Realtek ALC257", DefaultLayout = 97, Layouts = new[] { 97, 11, 18, 86, 96, 99, 100, 101 }, BrandLayouts = new Dictionary<string, int[]> { ["lenovo"] = new[] { 97, 11, 18, 86, 99 } } },
            ["10EC0256"] = new CodecEntry { Name = "Realtek ALC256 (ALC3246)", DefaultLayout = 11, Layouts = new[] { 11, 13, 21, 28, 56, 66, 69, 76, 97 }, BrandLayouts = new Dictionary<string, int[]> { ["dell"] = new[] { 11, 13, 21, 56, 66, 69 } } },
            ["10EC0255"] = new CodecEntry { Name = "Realtek ALC255 (ALC3234)", DefaultLayout = 11, Layouts = new[] { 11, 3, 13, 17, 18, 27, 28, 30, 71, 99 } },
            ["10EC0285"] = new CodecEntry { Name = "Realtek ALC285", DefaultLayout = 11, Layouts = new[] { 11, 21, 31, 51, 61, 71, 81, 88 } },
            ["10EC0287"] = new CodecEntry { Name = "Realtek ALC287", DefaultLayout = 21, Layouts = new[] { 21, 11, 31, 69 } },
            ["10EC0289"] = new CodecEntry { Name = "Realtek ALC289", DefaultLayout = 11, Layouts = new[] { 11, 15, 21, 28, 87, 99 } },
            ["10EC0294"] = new CodecEntry { Name = "Realtek ALC294", DefaultLayout = 11, Layouts = new[] { 11, 12, 13, 21, 22, 28, 44, 66 } },
            ["10EC0295"] = new CodecEntry { Name = "Realtek ALC295 (ALC3254)", DefaultLayout = 13, Layouts = new[] { 13, 1, 3, 14, 15, 21, 22, 28, 77 } },
            ["10EC0298"] = new CodecEntry { Name = "Realtek ALC298", DefaultLayout = 11, Layouts = new[] { 11, 3, 13, 28, 29, 30, 47, 72, 99 } },
            ["10EC0269"] = new CodecEntry { Name = "Realtek ALC269", DefaultLayout = 11, Layouts = new[] { 11, 1, 3, 13, 27, 28, 29, 32, 88 } },
            ["10EC0233"] = new CodecEntry { Name = "Realtek ALC233", DefaultLayout = 11, Layouts = new[] { 11, 3, 4, 5, 13, 27, 28, 33 } },
            ["10EC0236"] = new CodecEntry { Name = "Realtek ALC236", DefaultLayout = 11, Layouts = new[] { 11, 3, 12, 14, 15, 16, 17, 36, 54 } },
            ["10EC0245"] = new CodecEntry { Name = "Realtek ALC245", DefaultLayout = 11, Layouts = new[] { 11, 12, 13 } },
            ["10EC0887"] = new CodecEntry { Name = "Realtek ALC887", DefaultLayout = 1, Layouts = new[] { 1, 2, 3, 5, 7, 11, 13, 17, 18, 20, 40, 50, 52, 99 } },
            ["10EC0892"] = new CodecEntry { Name = "Realtek ALC892", DefaultLayout = 1, Layouts = new[] { 1, 2, 3, 5, 7, 11, 12, 15, 18, 22, 28, 31, 90, 99 } },
            ["10EC0897"] = new CodecEntry { Name = "Realtek ALC897", DefaultLayout = 11, Layouts = new[] { 11, 12, 13, 21, 23, 66, 69 } },
            ["10EC1200"] = new CodecEntry { Name = "Realtek ALC1200", DefaultLayout = 1, Layouts = new[] { 1, 2, 3, 11, 49, 50, 51, 52 } },
            ["10EC1220"] = new CodecEntry { Name = "Realtek ALC1220", DefaultLayout = 1, Layouts = new[] { 1, 2, 3, 5, 7, 11, 13, 15, 16, 21, 27, 28, 29, 34 } },
            ["14F1510F"] = new CodecEntry { Name = "Conexant CX20751/2", DefaultLayout = 3, Layouts = new[] { 3, 21, 28 } },
            ["14F15111"] = new CodecEntry { Name = "Conexant CX20753/4", DefaultLayout = 3, Layouts = new[] { 3, 14, 15, 21, 28 } },
            ["14F11F86"] = new CodecEntry { Name = "Conexant CX8070", DefaultLayout = 15, Layouts = new[] { 15, 20 } }
        };

        public static MachineProfile ScanThisMachine(Action<string> log = null)
        {
            var p = new MachineProfile();
            void Log(string s) => log?.Invoke(s);

            ScanSystemAndChassis(p);
            ScanCpu(p);
            ScanLiveAcpiDsdt(p, Log);
            ScanPnpAndPci(p);
            ScanStorage(p);
            ScanSleepCapabilities(p);
            ClassifyCompatibility(p);

            Log($"Equipo detectado: {p.Manufacturer} {p.Model} ({(p.IsLaptop ? "Laptop" : "Desktop/Mini-PC")}) [Pack: {p.OemPack}]");
            Log($"CPU: {p.CpuName} -> {p.CpuGenerationLabel} (Model 0x{p.CpuModel:X2}, Stepping {p.CpuStepping})");
            if (p.DsdtScanned)
                Log($"ACPI DSDT en vivo: Root={(p.DsdtHasPc00 ? "PC00" : "PCI0")} | AWAC={p.DsdtHasAwac} | GPRW={p.DsdtHasGprw} | PMCR={p.DsdtHasPmcr}");
            Log($"Gráficos: {p.GraphicsDriver} | Intel iGPU: {(p.HasIntelIgpu ? p.IntelIgpuDevId : "No")} | AMD dGPU: {(p.HasSupportedAmdDgpu ? p.AmdDgpuDevId : "No")} | dGPU no soportada: {(p.HasUnsupportedDgpu ? p.UnsupportedDgpuName : "No")}");
            Log($"Audio: {p.AudioCodecName} ({p.AudioCodecId}) -> layout-id={p.AudioLayoutId} | DMIC SST: {p.HasIntelSstDmic}");
            Log($"Red: Wi-Fi={p.WifiType} ({p.WifiName}) | Ethernet={p.EthernetDriver} ({p.EthernetName})");
            Log($"Touchpad: {p.TouchpadBus} ({p.TouchpadDetails}) | Thunderbolt 4 NHI: {(p.HasThunderbolt4Nhi ? string.Join(",", p.ThunderboltNhiIds) : "No")}");
            Log($"Energía BIOS: S3={(p.SupportsS3Sleep ? "Sí" : "No")} | SMBIOS recomendado: {p.RecommendedSmbios}");
            return p;
        }

        private static bool ContainsBytes(byte[] haystack, byte[] needle)
        {
            if (haystack == null || needle == null || needle.Length == 0 || haystack.Length < needle.Length)
                return false;
            for (int i = 0; i <= haystack.Length - needle.Length; i++)
            {
                bool match = true;
                for (int j = 0; j < needle.Length; j++)
                {
                    if (haystack[i + j] != needle[j]) { match = false; break; }
                }
                if (match) return true;
            }
            return false;
        }

        private static void ScanLiveAcpiDsdt(MachineProfile p, Action<string> log)
        {
            try
            {
                // 'ACPI' = 0x41435049 (big-endian signature passed as uint), 'DSDT' = 0x54445344 (little-endian table ID)
                const uint sigAcpi = 0x41435049;
                const uint idDsdt = 0x54445344;
                uint size = GetSystemFirmwareTable(sigAcpi, idDsdt, null, 0);
                if (size < 36 || size > 16 * 1024 * 1024) return;
                byte[] dsdt = new byte[size];
                uint read = GetSystemFirmwareTable(sigAcpi, idDsdt, dsdt, size);
                if (read < 36) return;

                p.DsdtScanned = true;
                bool hasPc00 = ContainsBytes(dsdt, Encoding.ASCII.GetBytes("PC00"));
                bool hasPci0 = ContainsBytes(dsdt, Encoding.ASCII.GetBytes("PCI0"));
                p.DsdtHasPc00 = hasPc00 && !hasPci0;
                p.DsdtHasAwac = ContainsBytes(dsdt, Encoding.ASCII.GetBytes("AWAC")) &&
                                ContainsBytes(dsdt, Encoding.ASCII.GetBytes("STAS"));
                // Method (GPRW, 2, ...) starts with 0x14 <pkgLen> 'G' 'P' 'R' 'W' 0x02
                p.DsdtHasGprw = ContainsBytes(dsdt, new byte[] { 0x47, 0x50, 0x52, 0x57, 0x02 });
                p.DsdtHasPmcr = ContainsBytes(dsdt, Encoding.ASCII.GetBytes("PMCR"));
            }
            catch (Exception ex)
            {
                log?.Invoke("[INFO] Lectura directa de DSDT omitida (" + ex.Message + "); usando reglas por generación.");
            }
        }

        private static void ScanSystemAndChassis(MachineProfile p)
        {
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Manufacturer, Model, SystemFamily FROM Win32_ComputerSystem"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        p.Manufacturer = (Convert.ToString(obj["Manufacturer"]) ?? "Unknown").Trim();
                        string model = (Convert.ToString(obj["Model"]) ?? "").Trim();
                        string fam = (Convert.ToString(obj["SystemFamily"]) ?? "").Trim();
                        p.Model = string.IsNullOrEmpty(fam) || model.IndexOf(fam, StringComparison.OrdinalIgnoreCase) >= 0
                            ? model
                            : $"{fam} ({model})";
                    }
                }
            }
            catch { }

            bool hasBattery = false;
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT DeviceID FROM Win32_Battery"))
                {
                    foreach (ManagementObject _ in s.Get()) { hasBattery = true; break; }
                }
            }
            catch { }

            bool laptopChassis = hasBattery;
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT ChassisTypes FROM Win32_SystemEnclosure"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        if (obj["ChassisTypes"] is ushort[] types)
                        {
                            if (types.Any(t => t == 8 || t == 9 || t == 10 || t == 11 || t == 14 || t == 30 || t == 31 || t == 32))
                                laptopChassis = true;
                        }
                    }
                }
            }
            catch { }
            p.IsLaptop = laptopChassis;

            string mfgLow = p.Manufacturer.ToLowerInvariant();
            string modLow = p.Model.ToLowerInvariant();
            if (mfgLow.Contains("lenovo") && (modLow.Contains("thinkpad") || modLow.Contains("20w") || modLow.Contains("20u") || modLow.Contains("20s") || modLow.Contains("20x")))
            {
                p.OemPack = "lenovo_thinkpad";
                if (modLow.Contains("t14 gen 2") || modLow.Contains("20w0") || modLow.Contains("20w1"))
                    p.IsThinkPadT14Gen2 = true;
            }
            else if (mfgLow.Contains("dell")) p.OemPack = "dell";
            else if (mfgLow.Contains("hp") || mfgLow.Contains("hewlett"))
            {
                p.OemPack = "hp";
                p.IsHpLaptop = p.IsLaptop;
            }
            else if (mfgLow.Contains("asus")) p.OemPack = "asus";
            else if (mfgLow.Contains("acer")) p.OemPack = "acer";
            else p.OemPack = p.IsLaptop ? "generic_laptop" : "generic_desktop";
        }

        private static void ScanCpu(MachineProfile p)
        {
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name, Manufacturer, Caption, NumberOfCores, NumberOfLogicalProcessors FROM Win32_Processor"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        p.CpuName = (Convert.ToString(obj["Name"]) ?? "Unknown CPU").Trim();
                        p.CpuVendor = (Convert.ToString(obj["Manufacturer"]) ?? "GenuineIntel").Trim();
                        p.CpuCores = obj["NumberOfCores"] != null ? Convert.ToInt32(obj["NumberOfCores"]) : 4;
                        p.CpuThreads = obj["NumberOfLogicalProcessors"] != null ? Convert.ToInt32(obj["NumberOfLogicalProcessors"]) : 8;
                        string caption = Convert.ToString(obj["Caption"]) ?? "";
                        var mFam = Regex.Match(caption, @"Family\s+(\d+)", RegexOptions.IgnoreCase);
                        var mMod = Regex.Match(caption, @"Model\s+(\d+)", RegexOptions.IgnoreCase);
                        var mStp = Regex.Match(caption, @"Stepping\s+(\d+)", RegexOptions.IgnoreCase);
                        if (mFam.Success) p.CpuFamily = int.Parse(mFam.Groups[1].Value);
                        if (mMod.Success) p.CpuModel = int.Parse(mMod.Groups[1].Value);
                        if (mStp.Success) p.CpuStepping = int.Parse(mStp.Groups[1].Value);
                        break;
                    }
                }
            }
            catch { }

            if (!p.CpuVendor.Equals("GenuineIntel", StringComparison.OrdinalIgnoreCase))
            {
                p.CpuGeneration = "unsupported_vendor";
                p.CpuGenerationLabel = $"CPU no Intel ({p.CpuVendor})";
                return;
            }

            string name = p.CpuName;
            switch (p.CpuModel)
            {
                case 78:
                case 94:
                    p.CpuGeneration = "skylake";
                    p.CpuGenerationLabel = "Intel 6ª Gen (Skylake)";
                    break;
                case 142:
                    if (Regex.IsMatch(name, @"\b(10\d{3}|i[3579]-10)"))
                    {
                        p.CpuGeneration = "cometlake";
                        p.CpuGenerationLabel = "Intel 10ª Gen (Comet Lake-U)";
                    }
                    else if (p.CpuStepping >= 11 || Regex.IsMatch(name, @"\b(8[256]65|8[123567]65)"))
                    {
                        p.CpuGeneration = "coffeelake";
                        p.CpuGenerationLabel = "Intel 8ª Gen (Whiskey Lake / Coffee Lake)";
                    }
                    else
                    {
                        p.CpuGeneration = "kabylake";
                        p.CpuGenerationLabel = "Intel 7ª/8ª Gen (Kaby Lake)";
                    }
                    break;
                case 158:
                    if (p.CpuStepping >= 10 || Regex.IsMatch(name, @"\b([89]\d{3})"))
                    {
                        p.CpuGeneration = "coffeelake";
                        p.CpuGenerationLabel = "Intel 8ª/9ª Gen (Coffee Lake)";
                    }
                    else
                    {
                        p.CpuGeneration = "kabylake";
                        p.CpuGenerationLabel = "Intel 7ª Gen (Kaby Lake)";
                    }
                    break;
                case 165:
                case 166:
                    p.CpuGeneration = "cometlake";
                    p.CpuGenerationLabel = "Intel 10ª Gen (Comet Lake)";
                    break;
                case 126:
                    p.CpuGeneration = "icelake";
                    p.CpuGenerationLabel = "Intel 10ª Gen Mobile (Ice Lake)";
                    break;
                case 140:
                case 141:
                    p.CpuGeneration = "tigerlake";
                    p.CpuGenerationLabel = "Intel 11ª Gen (Tiger Lake Iris Xe)";
                    break;
                case 167:
                    p.CpuGeneration = "rocketlake";
                    p.CpuGenerationLabel = "Intel 11ª Gen Desktop (Rocket Lake)";
                    break;
                case 190:
                    p.CpuGeneration = "alderlake_n";
                    p.CpuGenerationLabel = "Intel 12ª Gen (Alder Lake-N / Twin Lake)";
                    break;
                case 151:
                case 154:
                    p.CpuGeneration = "alderlake";
                    p.CpuGenerationLabel = "Intel 12ª Gen (Alder Lake Híbrido)";
                    break;
                case 183:
                case 186:
                case 191:
                    p.CpuGeneration = "raptorlake";
                    p.CpuGenerationLabel = "Intel 13ª/14ª Gen (Raptor Lake Híbrido)";
                    break;
                default:
                    if (Regex.IsMatch(name, @"\b(N95|N97|N100|N150|N200|N305)\b")) { p.CpuGeneration = "alderlake_n"; p.CpuGenerationLabel = "Intel 12ª Gen (Alder Lake-N)"; }
                    else if (Regex.IsMatch(name, @"i[3579]-1[34]\d{3}")) { p.CpuGeneration = "raptorlake"; p.CpuGenerationLabel = "Intel 13ª/14ª Gen (Raptor Lake)"; }
                    else if (Regex.IsMatch(name, @"i[3579]-12\d{3}")) { p.CpuGeneration = "alderlake"; p.CpuGenerationLabel = "Intel 12ª Gen (Alder Lake)"; }
                    else if (Regex.IsMatch(name, @"i[3579]-11\d{2}G|i[3579]-11\d{3}H")) { p.CpuGeneration = "tigerlake"; p.CpuGenerationLabel = "Intel 11ª Gen (Tiger Lake)"; }
                    else if (Regex.IsMatch(name, @"i[3579]-11\d{3}")) { p.CpuGeneration = "rocketlake"; p.CpuGenerationLabel = "Intel 11ª Gen Desktop (Rocket Lake)"; }
                    else if (Regex.IsMatch(name, @"i[3579]-10\d{2}G")) { p.CpuGeneration = "icelake"; p.CpuGenerationLabel = "Intel 10ª Gen Mobile (Ice Lake)"; }
                    else if (Regex.IsMatch(name, @"i[3579]-10\d{3}")) { p.CpuGeneration = "cometlake"; p.CpuGenerationLabel = "Intel 10ª Gen (Comet Lake)"; }
                    else if (Regex.IsMatch(name, @"i[3579]-[89]\d{3}")) { p.CpuGeneration = "coffeelake"; p.CpuGenerationLabel = "Intel 8ª/9ª Gen (Coffee Lake)"; }
                    else if (Regex.IsMatch(name, @"i[3579]-7\d{3}")) { p.CpuGeneration = "kabylake"; p.CpuGenerationLabel = "Intel 7ª Gen (Kaby Lake)"; }
                    else if (Regex.IsMatch(name, @"i[3579]-6\d{3}")) { p.CpuGeneration = "skylake"; p.CpuGenerationLabel = "Intel 6ª Gen (Skylake)"; }
                    else { p.CpuGeneration = "unknown"; p.CpuGenerationLabel = $"Intel Model 0x{p.CpuModel:X2}"; }
                    break;
            }
        }

        private static void ScanPnpAndPci(MachineProfile p)
        {
            var pciRx = new Regex(@"PCI\\VEN_([0-9A-F]{4})&DEV_([0-9A-F]{4})", RegexOptions.IgnoreCase);
            // Matches BOTH classic HDAUDIO\ and modern Windows 11 Intel Smart Sound INTELAUDIO\!
            var hdaRx = new Regex(@"(?:HDAUDIO|INTELAUDIO)\\FUNC_01&VEN_([0-9A-F]{4})&DEV_([0-9A-F]{4})", RegexOptions.IgnoreCase);
            bool foundI2cTouchpad = false;
            bool foundSmbusSynaptics = false;

            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name, PNPDeviceID, PNPClass, Service FROM Win32_PnPEntity"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        string pnpId = Convert.ToString(obj["PNPDeviceID"]) ?? "";
                        string name = Convert.ToString(obj["Name"]) ?? "";
                        string cls = Convert.ToString(obj["PNPClass"]) ?? "";
                        string pnpUp = pnpId.ToUpperInvariant();
                        string nameLow = name.ToLowerInvariant();

                        // 1. HDAudio / Intel SST Codec detection
                        var mh = hdaRx.Match(pnpId);
                        if (mh.Success)
                        {
                            string codecKey = (mh.Groups[1].Value + mh.Groups[2].Value).ToUpperInvariant();
                            if (!codecKey.StartsWith("8086") && !codecKey.StartsWith("10DE") && !codecKey.StartsWith("1002"))
                            {
                                p.AudioCodecId = codecKey;
                                if (AudioCodecDb.TryGetValue(codecKey, out var ce))
                                {
                                    p.AudioCodecName = ce.Name;
                                    string brandKey = p.OemPack.StartsWith("lenovo") ? "lenovo" : p.OemPack;
                                    if (ce.BrandLayouts != null && ce.BrandLayouts.TryGetValue(brandKey, out var bl) && bl.Length > 0)
                                    {
                                        p.AudioLayoutId = bl[0];
                                        p.AudioLayoutCandidates = bl.Concat(ce.Layouts).Distinct().ToList();
                                    }
                                    else
                                    {
                                        p.AudioLayoutId = ce.DefaultLayout;
                                        p.AudioLayoutCandidates = ce.Layouts.ToList();
                                    }
                                }
                                else
                                {
                                    p.AudioCodecName = $"HDA Codec {codecKey}";
                                }
                            }
                        }

                        if (nameLow.Contains("intel") && (nameLow.Contains("smart sound") || nameLow.Contains("dmic") || nameLow.Contains("digital microphone")))
                            p.HasIntelSstDmic = true;

                        // Touchpad detection
                        if (p.IsLaptop)
                        {
                            if (pnpUp.Contains("HID\\") && (pnpUp.Contains("I2C") || pnpUp.Contains("ELAN") || pnpUp.Contains("SYNA") || pnpUp.Contains("DELL") || pnpUp.Contains("MSFT0001") || pnpUp.Contains("PNP0C50"))
                                && (nameLow.Contains("touch") || nameLow.Contains("i2c hid") || nameLow.Contains("trackpad") || nameLow.Contains("precision")))
                            {
                                foundI2cTouchpad = true;
                                p.TouchpadDetails = $"I2C HID ({name})";
                            }
                            else if (pnpUp.Contains("ACPI\\SYN") || pnpUp.Contains("ACPI\\LEN00") || nameLow.Contains("synaptics smbus"))
                            {
                                foundSmbusSynaptics = true;
                                if (!foundI2cTouchpad) p.TouchpadDetails = $"Synaptics SMBus/PS2 ({name})";
                            }
                        }

                        var mp = pciRx.Match(pnpId);
                        if (!mp.Success) continue;
                        string ven = mp.Groups[1].Value.ToUpperInvariant();
                        string dev = mp.Groups[2].Value.ToUpperInvariant();

                        // Display / GPU
                        if (cls.Equals("Display", StringComparison.OrdinalIgnoreCase))
                        {
                            if (ven == "8086")
                            {
                                if (p.HasIntelIgpu && p.IntelIgpuDevId != dev)
                                    p.MultipleIntelAdapters = true;
                                p.HasIntelIgpu = true;
                                p.IntelIgpuDevId = dev;
                                p.IntelIgpuName = name;
                            }
                            else if (ven == "1002")
                            {
                                if (SupportedAmdPolarisVega.Contains(dev))
                                {
                                    p.HasSupportedAmdDgpu = true;
                                    p.AmdDgpuDevId = dev;
                                    p.AmdDgpuName = name;
                                }
                                else if (SupportedAmdNavi.Contains(dev))
                                {
                                    p.HasSupportedAmdDgpu = true;
                                    p.AmdDgpuDevId = dev;
                                    p.AmdDgpuName = name;
                                    p.AmdDgpuNeedsPikera = true;
                                }
                                else if (AmdNeedsNootRxOrSpoof.Contains(dev))
                                {
                                    p.HasUnsupportedDgpu = true;
                                    p.UnsupportedDgpuName = $"{name} (requiere NootRX o spoof device-id)";
                                }
                                else
                                {
                                    p.HasUnsupportedDgpu = true;
                                    p.UnsupportedDgpuName = name;
                                }
                            }
                            else if (ven == "10DE")
                            {
                                p.HasUnsupportedDgpu = true;
                                p.UnsupportedDgpuName = name;
                            }
                        }

                        // Thunderbolt 4 / USB4 NHI
                        if (ven == "8086" && ThunderboltNhiIds.Contains(dev))
                        {
                            p.HasThunderbolt4Nhi = true;
                            if (!p.ThunderboltNhiIds.Contains(dev))
                                p.ThunderboltNhiIds.Add(dev);
                        }

                        // Network (Wi-Fi & Ethernet — includes Killer Intel AX1650/AX1675!)
                        if (cls.Equals("Net", StringComparison.OrdinalIgnoreCase))
                        {
                            bool isWifi = nameLow.Contains("wi-fi") || nameLow.Contains("wifi") || nameLow.Contains("wireless")
                                       || nameLow.Contains("wlan") || nameLow.Contains("802.11") || nameLow.Contains("killer")
                                       || nameLow.Contains("ax2") || nameLow.Contains("ax16") || nameLow.Contains("ac 9")
                                       || nameLow.Contains("8265") || nameLow.Contains("7265");
                            if (isWifi)
                            {
                                if (ven == "8086") { p.WifiType = "intel"; p.WifiName = name; }
                                else if (ven == "14E4") { p.WifiType = "broadcom"; p.WifiName = name; }
                                else if (p.WifiType == "none") { p.WifiType = "unsupported"; p.WifiName = name; }
                            }
                            else if (!nameLow.Contains("virtual") && !nameLow.Contains("wan miniport") && !nameLow.Contains("tap-") && !nameLow.Contains("bluetooth"))
                            {
                                if (ven == "8086")
                                {
                                    if (dev == "15F2" || dev == "15F3" || dev == "125B" || dev == "125C" || dev == "125D" || dev == "3100")
                                        p.EthernetDriver = "AppleIGC.kext";
                                    else
                                        p.EthernetDriver = "IntelMausi.kext";
                                    p.EthernetName = name;
                                }
                                else if (ven == "10EC" && (dev == "8125" || dev == "3000")) { p.EthernetDriver = "LucyRTL8125Ethernet.kext"; p.EthernetName = name; }
                                else if (ven == "10EC" && (dev == "8168" || dev == "8111" || dev == "8161" || dev == "8169")) { p.EthernetDriver = "RealtekRTL8111.kext"; p.EthernetName = name; }
                                else if (ven == "1969") { p.EthernetDriver = "AtherosE2200Ethernet.kext"; p.EthernetName = name; }
                            }
                        }

                        // Card readers
                        if (ven == "10EC" && (dev == "522A" || dev == "5229" || dev == "5227" || dev == "5249" || dev == "525A" || dev == "5260" || dev == "5287"))
                            p.CardReaderType = "realtek";
                        else if (ven == "17A0" && (dev == "9750" || dev == "9755"))
                            p.CardReaderType = "genesys";
                    }
                }
            }
            catch { }

            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name, PNPDeviceID FROM Win32_PnPEntity WHERE PNPClass='Bluetooth'"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        string pid = (Convert.ToString(obj["PNPDeviceID"]) ?? "").ToUpperInvariant();
                        string nm = (Convert.ToString(obj["Name"]) ?? "").ToLowerInvariant();
                        if (pid.Contains("VID_8087") || nm.Contains("intel")) p.HasIntelBluetooth = true;
                        else if (pid.Contains("VID_0A5C") || pid.Contains("VID_05AC") || nm.Contains("broadcom")) p.HasBroadcomBluetooth = true;
                    }
                }
            }
            catch { }

            if (p.IsLaptop)
            {
                if (p.OemPack == "lenovo_thinkpad" && foundSmbusSynaptics)
                    p.TouchpadBus = "smbus_synaptics";
                else if (foundI2cTouchpad)
                    p.TouchpadBus = "i2c_hid";
                else if (foundSmbusSynaptics)
                    p.TouchpadBus = "smbus_synaptics";
                else
                    p.TouchpadBus = "ps2";
            }
            else
            {
                p.TouchpadBus = "none";
                p.TouchpadDetails = "Desktop (teclado/mouse USB)";
            }
        }

        private static void ScanStorage(MachineProfile p)
        {
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Model, InterfaceType, PNPDeviceID FROM Win32_DiskDrive"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        string mod = (Convert.ToString(obj["Model"]) ?? "").ToUpperInvariant();
                        string pid = (Convert.ToString(obj["PNPDeviceID"]) ?? "").ToUpperInvariant();
                        if (pid.Contains("NVME") || mod.Contains("NVME") || mod.Contains("PC711") || mod.Contains("PM9"))
                            p.HasNvme = true;
                        if (mod.Contains("PC711") || mod.Contains("HFS512GDE9X073N") || mod.Contains("HFS256GDE9X073N") || mod.Contains("HFS001TDE9X073N"))
                            p.HasSkHynixPc711 = true;
                    }
                }
            }
            catch { }
        }

        private static void ScanSleepCapabilities(MachineProfile p)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "powercfg.exe",
                    Arguments = "/a",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                };
                using (var proc = Process.Start(psi))
                {
                    string outTxt = proc.StandardOutput.ReadToEnd();
                    proc.WaitForExit(4000);
                    string low = outTxt.ToLowerInvariant();
                    int notAvailIdx = low.IndexOf("not available");
                    if (notAvailIdx < 0) notAvailIdx = low.IndexOf("no están disponibles");
                    if (notAvailIdx < 0) notAvailIdx = low.IndexOf("no disponibles");
                    string availPart = notAvailIdx > 0 ? low.Substring(0, notAvailIdx) : low;

                    p.SupportsS3Sleep = availPart.Contains("(s3)");
                    p.OnlyModernStandbyS0ix = !p.SupportsS3Sleep && (availPart.Contains("s0") || availPart.Contains("modern"));
                }
            }
            catch
            {
                p.SupportsS3Sleep = true;
            }
        }

        public static void ClassifyCompatibility(MachineProfile p)
        {
            p.GraphicsReview = true;
            p.RequiresGraphicsRootPatch = false;
            p.Warnings.Clear();
            p.Notes.Clear();

            switch (p.CpuGeneration)
            {
                case "skylake":
                    p.GraphicsDriver = "WhateverGreen";
                    p.RecommendedSmbios = p.IsLaptop ? "MacBookPro15,2" : "iMac19,1";
                    p.Notes.Add("Skylake iGPU se spoofea a Kaby Lake con SMBIOS nativo de Sequoia 15 (" + p.RecommendedSmbios + ").");
                    break;
                case "kabylake":
                    p.GraphicsDriver = "WhateverGreen";
                    p.RecommendedSmbios = p.IsLaptop ? "MacBookPro15,2" : "iMac19,1";
                    break;
                case "coffeelake":
                    p.GraphicsDriver = "WhateverGreen";
                    p.RecommendedSmbios = p.IsLaptop ? "MacBookPro15,2" : "iMac19,1";
                    break;
                case "cometlake":
                    p.GraphicsDriver = "WhateverGreen";
                    p.RecommendedSmbios = p.IsLaptop ? "MacBookPro16,1" : "iMac20,1";
                    break;
                case "icelake":
                    p.GraphicsDriver = "WhateverGreen";
                    p.RecommendedSmbios = "MacBookPro16,2";
                    break;
                case "tigerlake":
                    p.GraphicsDriver = p.HasSupportedAmdDgpu && !p.IsLaptop ? "WhateverGreen" : "WhateverXe";
                    p.RequiresGraphicsRootPatch = p.GraphicsDriver == "WhateverXe";
                    p.RecommendedSmbios = p.IsLaptop || p.GraphicsDriver == "WhateverXe" ? "MacBookPro16,2" : "iMac20,1";
                    break;
                case "rocketlake":
                    p.GraphicsDriver = "WhateverGreen";
                    p.RecommendedSmbios = p.HasSupportedAmdDgpu ? "MacPro7,1" : "iMac20,1";
                    if (!p.HasSupportedAmdDgpu)
                        p.Warnings.Add("Rocket Lake iGPU (UHD 750) no tiene aceleración nativa en macOS; se recomienda una GPU AMD compatible.");
                    break;
                case "alderlake_n":
                    p.GraphicsDriver = "WhateverXe";
                    p.RequiresGraphicsRootPatch = true;
                    p.RecommendedSmbios = "MacBookPro16,2";
                    break;
                case "alderlake":
                case "raptorlake":
                    if (p.HasSupportedAmdDgpu && !p.IsLaptop)
                    {
                        p.GraphicsDriver = "WhateverGreen";
                        p.RequiresGraphicsRootPatch = false;
                        p.RecommendedSmbios = "MacPro7,1";
                    }
                    else
                    {
                        p.GraphicsDriver = "WhateverXe";
                        p.RequiresGraphicsRootPatch = true;
                        p.RecommendedSmbios = "MacBookPro16,2";
                        p.Warnings.Add("Alder/Raptor Lake iGPU usa WhateverXe experimental; en desktops se recomienda dGPU AMD (Polaris/Vega/Navi).");
                    }
                    break;
                default:
                    p.CompatibilityLevel = "UNSUPPORTED";
                    p.Warnings.Add($"CPU no soportado automáticamente ({p.CpuName}). Este generador universal soporta Intel 6ª a 14ª Gen.");
                    return;
            }

            // IDs from the project fixtures. Unknown combinations are not evidence of Xe support.
            string id = (p.IntelIgpuDevId ?? "").Trim().ToUpperInvariant();
            string adapter = "8086:" + id;
            bool amd = p.HasSupportedAmdDgpu && !p.IsLaptop &&
                Regex.IsMatch(p.AmdDgpuDevId ?? "", "^[A-Fa-f0-9]{4}$") &&
                p.AmdDgpuDevId != "0000" && !string.Equals(p.AmdDgpuDevId, "FFFF", StringComparison.OrdinalIgnoreCase);
            string driver = null;
            if (amd)
            {
                adapter = "1002:" + p.AmdDgpuDevId;
                driver = "WhateverGreen";
            }
            else if (p.HasIntelIgpu && !p.MultipleIntelAdapters)
            {
                switch (p.CpuGeneration + "/" + id)
                {
                    case "tigerlake/9A49":
                    case "alderlake_n/46D1":
                    case "alderlake/46A6":
                        driver = "WhateverXe"; break;
                    case "skylake/1916":
                    case "kabylake/5916":
                    case "coffeelake/3EA0":
                    case "coffeelake/3E98":
                    case "cometlake/9B41":
                    case "icelake/8A52":
                        driver = "WhateverGreen"; break;
                }
            }
            p.GraphicsReview = driver == null;
            p.GraphicsDriver = driver ?? "VESA";
            p.RequiresGraphicsRootPatch = driver == "WhateverXe";
            p.GraphicsEvidence = p.BuildType + " | " + p.CpuGeneration + " | " + adapter + " -> " + p.GraphicsDriver;
            p.Notes.Add(p.GraphicsEvidence);
            if (p.GraphicsReview)
                p.Warnings.Add("GPU sin coincidencia PCI inequívoca. Se genera VESA para revisión manual. No se activará aceleración automática.");

            if (p.HasUnsupportedDgpu)
            {
                if (p.GraphicsDriver == "WhateverXe")
                    p.Warnings.Add($"GPU dedicada no soportada ({p.UnsupportedDgpuName}) junto con WhateverXe: configura 'Hybrid / iGPU' en BIOS.");
                else
                    p.Notes.Add($"GPU dedicada no soportada ({p.UnsupportedDgpuName}) será desactivada automáticamente en macOS (-wegnoegpu).");
            }

            if (p.WifiType == "unsupported")
                p.Warnings.Add($"Wi-Fi ({p.WifiName}) no tiene driver nativo en macOS (usa Ethernet, tethering USB o cambia a tarjeta Intel AX200/AX201).");

            if (p.OnlyModernStandbyS0ix)
                p.Warnings.Add("Tu BIOS está en Modern Standby (S0ix) sin S3. Si tu BIOS tiene 'Sleep State -> Linux (S3)', actívalo.");

            if (p.HasThunderbolt4Nhi)
                p.Notes.Add($"Thunderbolt 4 / USB4 detectado ({string.Join(", ", p.ThunderboltNhiIds)}): se incluirá OpenUSB4.kext parcheado con soporte S3.");

            p.CompatibilityLevel = p.Warnings.Count > 0 ? "WARNING" : "COMPATIBLE";
        }
    }

    internal sealed class TargetPresetItem
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public Func<MachineProfile> Factory { get; set; }

        public override string ToString() => DisplayName;
    }

    internal static class TargetPresets
    {
        public static readonly TargetPresetItem[] All =
        {
            new TargetPresetItem
            {
                Id = "preset_t14g2",
                DisplayName = "Preset: Lenovo ThinkPad T14 Gen 2 Intel (Tiger Lake + Iris Xe + Dual TB4)",
                Factory = () => Finalize(new MachineProfile
                {
                    Manufacturer = "LENOVO", Model = "ThinkPad T14 Gen 2 (20W1)", OemPack = "lenovo_thinkpad",
                    IsLaptop = true, IsThinkPadT14Gen2 = true, CpuName = "11th Gen Intel Core i5/i7 Tiger Lake",
                    CpuGeneration = "tigerlake", CpuGenerationLabel = "Intel 11ª Gen (Tiger Lake Iris Xe)",
                    HasIntelIgpu = true, IntelIgpuDevId = "9A49", IntelIgpuName = "Intel Iris Xe Graphics",
                    AudioCodecId = "10EC0257", AudioCodecName = "Realtek ALC257", AudioLayoutId = 97,
                    AudioLayoutCandidates = new List<int> { 97, 11, 18, 86, 99 }, HasIntelSstDmic = true,
                    WifiType = "intel", WifiName = "Intel Wi-Fi 6 AX201", HasIntelBluetooth = true,
                    EthernetDriver = "IntelMausi.kext", EthernetName = "Intel I219-LM",
                    TouchpadBus = "smbus_synaptics", TouchpadDetails = "Synaptics SMBus",
                    HasThunderbolt4Nhi = true, ThunderboltNhiIds = new List<string> { "9A1B", "9A1D" },
                    HasNvme = true, HasSkHynixPc711 = true, CardReaderType = "realtek"
                })
            },
            new TargetPresetItem
            {
                Id = "preset_tgl_laptop",
                DisplayName = "Preset: Laptop Intel 11ª Gen Tiger Lake (Iris Xe + I2C + Wi-Fi Intel + TB4)",
                Factory = () => Finalize(new MachineProfile
                {
                    Manufacturer = "Generic", Model = "Tiger Lake Laptop", OemPack = "generic_laptop",
                    IsLaptop = true, CpuName = "11th Gen Intel Core Tiger Lake",
                    CpuGeneration = "tigerlake", CpuGenerationLabel = "Intel 11ª Gen (Tiger Lake Iris Xe)",
                    HasIntelIgpu = true, IntelIgpuDevId = "9A49", IntelIgpuName = "Intel Iris Xe Graphics",
                    AudioCodecId = "10EC0289", AudioCodecName = "Realtek ALC289", AudioLayoutId = 11,
                    AudioLayoutCandidates = new List<int> { 11, 15, 21, 28, 87, 99 },
                    WifiType = "intel", WifiName = "Intel Wi-Fi 6 AX201", HasIntelBluetooth = true,
                    TouchpadBus = "i2c_hid", TouchpadDetails = "I2C HID Precision Touchpad",
                    HasThunderbolt4Nhi = true, ThunderboltNhiIds = new List<string> { "9A1B" },
                    HasNvme = true
                })
            },
            new TargetPresetItem
            {
                Id = "preset_cml_icl_laptop",
                DisplayName = "Preset: Laptop Intel 10ª Gen Comet Lake (UHD 620 + I2C + Wi-Fi Intel)",
                Factory = () => Finalize(new MachineProfile
                {
                    Manufacturer = "Generic", Model = "Comet Lake Laptop", OemPack = "generic_laptop",
                    IsLaptop = true, CpuName = "10th Gen Intel Core Comet Lake",
                    CpuGeneration = "cometlake", CpuGenerationLabel = "Intel 10ª Gen (Comet Lake)",
                    HasIntelIgpu = true, IntelIgpuDevId = "9B41", IntelIgpuName = "Intel UHD Graphics",
                    AudioCodecId = "10EC0295", AudioCodecName = "Realtek ALC295", AudioLayoutId = 13,
                    AudioLayoutCandidates = new List<int> { 13, 1, 3, 14, 15, 21, 22, 28, 77 },
                    WifiType = "intel", WifiName = "Intel Wi-Fi 6 AX200/AX201", HasIntelBluetooth = true,
                    EthernetDriver = "IntelMausi.kext", EthernetName = "Intel Gigabit Ethernet",
                    TouchpadBus = "i2c_hid", TouchpadDetails = "I2C HID Precision Touchpad",
                    HasNvme = true
                })
            },
            new TargetPresetItem
            {
                Id = "preset_cfl_laptop",
                DisplayName = "Preset: Laptop Intel 8ª/9ª Gen Coffee/Whiskey Lake (UHD 620 + I2C + Wi-Fi Intel)",
                Factory = () => Finalize(new MachineProfile
                {
                    Manufacturer = "Generic", Model = "Coffee/Whiskey Lake Laptop", OemPack = "generic_laptop",
                    IsLaptop = true, CpuName = "8th/9th Gen Intel Core Coffee/Whiskey Lake",
                    CpuGeneration = "coffeelake", CpuGenerationLabel = "Intel 8ª/9ª Gen (Coffee Lake)",
                    HasIntelIgpu = true, IntelIgpuDevId = "3EA0", IntelIgpuName = "Intel UHD Graphics 620",
                    AudioCodecId = "10EC0256", AudioCodecName = "Realtek ALC256", AudioLayoutId = 11,
                    AudioLayoutCandidates = new List<int> { 11, 13, 21, 28, 56, 66, 69, 76, 97 },
                    WifiType = "intel", WifiName = "Intel Wireless-AC 9560", HasIntelBluetooth = true,
                    EthernetDriver = "IntelMausi.kext", EthernetName = "Intel Gigabit Ethernet",
                    TouchpadBus = "i2c_hid", TouchpadDetails = "I2C HID Precision Touchpad",
                    HasNvme = true
                })
            },
            new TargetPresetItem
            {
                Id = "preset_skl_kbl_laptop",
                DisplayName = "Preset: Laptop Intel 6ª/7ª Gen Skylake/Kaby Lake (HD 520/620 + I2C + Wi-Fi Intel)",
                Factory = () => Finalize(new MachineProfile
                {
                    Manufacturer = "Generic", Model = "Skylake/Kaby Lake Laptop", OemPack = "generic_laptop",
                    IsLaptop = true, CpuName = "6th/7th Gen Intel Core Skylake/Kaby Lake",
                    CpuGeneration = "skylake", CpuGenerationLabel = "Intel 6ª Gen (Skylake)",
                    HasIntelIgpu = true, IntelIgpuDevId = "1916", IntelIgpuName = "Intel HD Graphics 520",
                    AudioCodecId = "10EC0255", AudioCodecName = "Realtek ALC255", AudioLayoutId = 11,
                    AudioLayoutCandidates = new List<int> { 11, 3, 13, 17, 18, 27, 28, 30, 71, 99 },
                    WifiType = "intel", WifiName = "Intel Dual Band Wireless-AC", HasIntelBluetooth = true,
                    EthernetDriver = "IntelMausi.kext", EthernetName = "Intel Gigabit Ethernet",
                    TouchpadBus = "i2c_hid", TouchpadDetails = "I2C HID Precision Touchpad",
                    HasNvme = true
                })
            },
            new TargetPresetItem
            {
                Id = "preset_adl_n_minipc",
                DisplayName = "Preset: Mini-PC Intel 12ª Gen Alder Lake-N (N95/N100/N305 + WhateverXe + 2.5GbE)",
                Factory = () => Finalize(new MachineProfile
                {
                    Manufacturer = "Generic", Model = "Alder Lake-N Mini-PC", OemPack = "generic_desktop",
                    IsLaptop = false, CpuName = "Intel Processor N100/N305 (Alder Lake-N)",
                    CpuGeneration = "alderlake_n", CpuGenerationLabel = "Intel 12ª Gen (Alder Lake-N / Twin Lake)",
                    HasIntelIgpu = true, IntelIgpuDevId = "46D1", IntelIgpuName = "Intel UHD Graphics (Alder Lake-N)",
                    AudioCodecId = "10EC0897", AudioCodecName = "Realtek ALC897", AudioLayoutId = 11,
                    AudioLayoutCandidates = new List<int> { 11, 12, 13, 21, 23, 66, 69 },
                    WifiType = "intel", WifiName = "Intel Wi-Fi 6 AX201", HasIntelBluetooth = true,
                    EthernetDriver = "LucyRTL8125Ethernet.kext", EthernetName = "Realtek 2.5GbE RTL8125",
                    TouchpadBus = "none", TouchpadDetails = "Desktop/Mini-PC (USB)",
                    HasNvme = true
                })
            },
            new TargetPresetItem
            {
                Id = "preset_adl_rpl_desktop",
                DisplayName = "Preset: Desktop Intel 12ª–14ª Gen Alder/Raptor Lake + AMD Radeon Navi + 2.5GbE",
                Factory = () => Finalize(new MachineProfile
                {
                    Manufacturer = "Generic", Model = "Alder/Raptor Lake Desktop", OemPack = "generic_desktop",
                    IsLaptop = false, CpuName = "12th-14th Gen Intel Core Desktop",
                    CpuGeneration = "raptorlake", CpuGenerationLabel = "Intel 13ª/14ª Gen (Raptor Lake Híbrido)",
                    HasIntelIgpu = false, HasSupportedAmdDgpu = true, AmdDgpuDevId = "73FF",
                    AmdDgpuName = "AMD Radeon RX 6600/6600 XT", AmdDgpuNeedsPikera = true,
                    AudioCodecId = "10EC0897", AudioCodecName = "Realtek ALC897", AudioLayoutId = 11,
                    AudioLayoutCandidates = new List<int> { 11, 12, 13, 21, 23, 66, 69 },
                    WifiType = "intel", WifiName = "Intel Wi-Fi 6E AX210/AX211", HasIntelBluetooth = true,
                    EthernetDriver = "LucyRTL8125Ethernet.kext", EthernetName = "Realtek 2.5GbE / Intel I225-V",
                    TouchpadBus = "none", TouchpadDetails = "Desktop (teclado/mouse USB)",
                    HasNvme = true
                })
            },
            new TargetPresetItem
            {
                Id = "preset_cfl_cml_brcm_desktop",
                DisplayName = "Preset: Desktop Intel 8ª–10ª Gen + AMD Radeon + Broadcom Wi-Fi (OCLP Modern Wireless)",
                Factory = () => Finalize(new MachineProfile
                {
                    Manufacturer = "Generic", Model = "Coffee/Comet Lake Broadcom Desktop", OemPack = "generic_desktop",
                    IsLaptop = false, CpuName = "8th-10th Gen Intel Core Desktop",
                    CpuGeneration = "coffeelake", CpuGenerationLabel = "Intel 8ª/9ª Gen (Coffee Lake)",
                    HasIntelIgpu = true, IntelIgpuDevId = "3E98", IntelIgpuName = "Intel UHD Graphics 630",
                    HasSupportedAmdDgpu = true, AmdDgpuDevId = "73FF",
                    AmdDgpuName = "AMD Radeon RX 6600 / Polaris / Vega", AmdDgpuNeedsPikera = true,
                    AudioCodecId = "10EC1220", AudioCodecName = "Realtek ALC1220", AudioLayoutId = 1,
                    AudioLayoutCandidates = new List<int> { 1, 2, 3, 5, 7, 11, 13, 15, 16, 21, 27, 28, 29, 34 },
                    WifiType = "broadcom", WifiName = "Broadcom BCM94360 (Fenvi T919 / DW1560)", HasBroadcomBluetooth = true,
                    EthernetDriver = "IntelMausi.kext", EthernetName = "Intel I219-V",
                    TouchpadBus = "none", TouchpadDetails = "Desktop (teclado/mouse USB)",
                    HasNvme = true
                })
            }
        };

        private static MachineProfile Finalize(MachineProfile p)
        {
            p.BuildType = "Built from Target Preset";
            p.DsdtScanned = false;
            HardwareScanner.ClassifyCompatibility(p);
            return p;
        }
    }
}
