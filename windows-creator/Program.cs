using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Management;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace UniversalHackintoshCreator
{
    internal sealed class UsbDiskInfo
    {
        public string DeviceId { get; set; }
        public int Index { get; set; }
        public string Model { get; set; }
        public long SizeBytes { get; set; }
        public string DriveLetter { get; set; }
        public double SizeGb => SizeBytes / (1024.0 * 1024.0 * 1024.0);

        public override string ToString()
        {
            string letter = string.IsNullOrEmpty(DriveLetter) ? "Sin letra" : DriveLetter;
            return $"Disco {Index} — {Model} ({SizeGb:F1} GB) [{letter}]";
        }
    }

    internal sealed class MainForm : Form
    {
        private sealed class MacOsTarget
        {
            public string Label { get; set; }
            public string BoardId { get; set; }
            public override string ToString() => Label;
        }

        private static readonly MacOsTarget[] MacOsTargets =
        {
            new MacOsTarget { Label = "macOS Sequoia 15 (Recomendado)", BoardId = "Mac-7BA5B2D9E42DDD94" },
            new MacOsTarget { Label = "macOS Sonoma 14",                BoardId = "Mac-827FAC58A8FDFA22" },
            new MacOsTarget { Label = "macOS Ventura 13",               BoardId = "Mac-B4831CEBD52A0C4C" }
        };

        private const string GenericMlb = "00000000000000000";

        private ComboBox _cmbTargetMode;
        private Label _lblCompatBadge;
        private TextBox _txtHwSummary;
        private ComboBox _cmbUsb;
        private Button _btnRefresh;
        private CheckBox _chkFormat;
        private CheckBox _chkRecovery;
        private ComboBox _cmbMacOsVersion;
        private CheckBox _chkSmbios;
        private CheckBox _chkMacApp;
        private Button _btnStart;
        private Button _btnExportEfi;
        private Button _btnCancel;
        private ProgressBar _progressBar;
        private Label _lblStatus;
        private TextBox _txtLog;

        private readonly List<UsbDiskInfo> _usbDisks = new List<UsbDiskInfo>();
        private MachineProfile _liveScannedProfile;
        private MachineProfile _profile;
        private CancellationTokenSource _cts;
        private bool _isRunning;

        public MainForm()
        {
            Text = "Universal Hackintosh USB Creator • EVALUACIÓN LOCAL (OpenCore 1.0.8 + OCLP)";
            Size = new Size(760, 756);
            MinimumSize = new Size(760, 756);
            MaximumSize = new Size(760, 756);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9.3f, FontStyle.Regular);
            BackColor = Color.FromArgb(245, 247, 251);

            BuildUi();
            Load += (s, e) =>
            {
                ScanHardwareAndPopulateUi();
                RefreshUsbList();
            };
            FormClosing += (s, e) =>
            {
                if (_isRunning)
                {
                    if (MessageBox.Show("Hay una operación en curso. ¿Seguro que deseas cancelar?",
                        "En curso", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.No)
                    {
                        e.Cancel = true;
                        return;
                    }
                    _cts?.Cancel();
                }
            };
        }

        private void BuildUi()
        {
            var header = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(760, 72),
                BackColor = Color.FromArgb(16, 24, 40)
            };
            header.Controls.Add(new Label
            {
                Text = "Universal Hackintosh Creator v2.2 — Auto-Detección + DSDT + OCLP + CNKL",
                Location = new Point(18, 12),
                Size = new Size(710, 26),
                Font = new Font("Segoe UI", 13.5f, FontStyle.Bold),
                ForeColor = Color.White
            });
            header.Controls.Add(new Label
            {
                Text = "Intel 6ª–14ª Gen  •  OpenCore 1.0.8  •  Broadcom Zero-SSV  •  WhateverXe (HDMI/HEVC/VP9)  •  CNKL RSA-2048",
                Location = new Point(20, 42),
                Size = new Size(710, 20),
                Font = new Font("Segoe UI", 9.0f, FontStyle.Regular),
                ForeColor = Color.FromArgb(180, 204, 232)
            });
            Controls.Add(header);

            // 1. Hardware auto-detection + Offline Target Preset card (OCLP custom_model style)
            var grpHw = new GroupBox
            {
                Text = "1. Equipo destino (Escaneo en vivo o Preset offline para otra PC)",
                Location = new Point(16, 82),
                Size = new Size(712, 194),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
            };
            _cmbTargetMode = new ComboBox
            {
                Location = new Point(14, 24),
                Size = new Size(684, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", 9.0f, FontStyle.Regular)
            };
            _cmbTargetMode.Items.Add("[Auto] Esta PC (Escaneo WMI + PCI + DSDT ACPI en vivo)");
            foreach (var preset in TargetPresets.All)
                _cmbTargetMode.Items.Add(preset);
            _cmbTargetMode.SelectedIndex = 0;
            _cmbTargetMode.SelectedIndexChanged += (s, e) => ApplySelectedTargetProfile();
            _lblCompatBadge = new Label
            {
                Text = "Analizando hardware...",
                Location = new Point(14, 54),
                Size = new Size(684, 22),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(0, 102, 204)
            };
            _txtHwSummary = new TextBox
            {
                Location = new Point(14, 78),
                Size = new Size(684, 104),
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                Font = new Font("Consolas", 8.6f, FontStyle.Regular),
                BackColor = Color.White,
                ForeColor = Color.FromArgb(30, 38, 52)
            };
            grpHw.Controls.Add(_cmbTargetMode);
            grpHw.Controls.Add(_lblCompatBadge);
            grpHw.Controls.Add(_txtHwSummary);
            Controls.Add(grpHw);

            // 2. USB picker
            var grpUsb = new GroupBox
            {
                Text = "2. Selecciona tu memoria USB (solo discos USB externos)",
                Location = new Point(16, 284),
                Size = new Size(712, 68),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
            };
            _cmbUsb = new ComboBox
            {
                Location = new Point(14, 27),
                Size = new Size(572, 28),
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", 9.3f, FontStyle.Regular)
            };
            _btnRefresh = new Button
            {
                Text = "Refrescar",
                Location = new Point(596, 26),
                Size = new Size(102, 28),
                Font = new Font("Segoe UI", 9f, FontStyle.Regular)
            };
            _btnRefresh.Click += (s, e) => RefreshUsbList();
            grpUsb.Controls.Add(_cmbUsb);
            grpUsb.Controls.Add(_btnRefresh);
            Controls.Add(grpUsb);

            // 3. Automatic options
            var grpOpts = new GroupBox
            {
                Text = "3. Automatización completa (OpenCore 1.0.8 + OCLP + CNKL RSA-2048)",
                Location = new Point(16, 360),
                Size = new Size(712, 128),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
            };
            _chkFormat = new CheckBox
            {
                Text = "Formatear USB en GPT + FAT32 (MACINSTALL; partición 16 GB UEFI en USBs > 28 GB)",
                Location = new Point(16, 24), Size = new Size(680, 22), Checked = true,
                Font = new Font("Segoe UI", 9.1f, FontStyle.Regular)
            };
            _chkRecovery = new CheckBox
            {
                Text = "Descargar Recovery oficial + verificar CNKL/RSA-2048:",
                Location = new Point(16, 50), Size = new Size(390, 22), Checked = true,
                Font = new Font("Segoe UI", 9.1f, FontStyle.Regular)
            };
            _cmbMacOsVersion = new ComboBox
            {
                Location = new Point(412, 48), Size = new Size(284, 24),
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", 9.0f, FontStyle.Regular)
            };
            foreach (var os in MacOsTargets) _cmbMacOsVersion.Items.Add(os);
            _cmbMacOsVersion.SelectedIndex = 0;
            _chkRecovery.CheckedChanged += (s, e) => _cmbMacOsVersion.Enabled = _chkRecovery.Checked;
            _chkSmbios = new CheckBox
            {
                Text = "Generar SMBIOS único (macserial.exe) + #Revision + validar con ocvalidate 1.0.8",
                Location = new Point(16, 76), Size = new Size(680, 22), Checked = true,
                Font = new Font("Segoe UI", 9.1f, FontStyle.Regular)
            };
            _chkMacApp = new CheckBox
            {
                Text = "Incluir app Zero-Python 'Universal Hackintosh Installer.app' v2.2 + Guardián Post-OTA",
                Location = new Point(16, 100), Size = new Size(680, 22), Checked = true,
                Font = new Font("Segoe UI", 9.1f, FontStyle.Regular)
            };
            grpOpts.Controls.AddRange(new Control[] { _chkFormat, _chkRecovery, _cmbMacOsVersion, _chkSmbios, _chkMacApp });
            Controls.Add(grpOpts);

            // Action buttons
            _btnStart = new Button
            {
                Text = "Crear USB Universal Personalizado (1 Clic)",
                Location = new Point(16, 498),
                Size = new Size(412, 42),
                BackColor = Color.FromArgb(0, 112, 210),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _btnStart.FlatAppearance.BorderSize = 0;
            _btnStart.Click += async (s, e) => await RunUsbBuildAsync(false);

            _btnExportEfi = new Button
            {
                Text = "Solo Exportar EFI",
                Location = new Point(438, 498),
                Size = new Size(162, 42),
                Font = new Font("Segoe UI", 9.3f, FontStyle.Bold)
            };
            _btnExportEfi.Click += async (s, e) => await RunUsbBuildAsync(true);

            _btnCancel = new Button
            {
                Text = "Cancelar",
                Location = new Point(610, 498),
                Size = new Size(118, 42),
                Enabled = false
            };
            _btnCancel.Click += (s, e) => { _cts?.Cancel(); Log("[AVISO] Cancelando..."); };

            Controls.AddRange(new Control[] { _btnStart, _btnExportEfi, _btnCancel });

            _lblStatus = new Label
            {
                Text = "Listo. Conecta tu USB o elige un preset offline y pulsa el botón azul.",
                Location = new Point(16, 548),
                Size = new Size(712, 20),
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                ForeColor = Color.FromArgb(35, 45, 65)
            };
            _progressBar = new ProgressBar
            {
                Location = new Point(16, 570),
                Size = new Size(712, 18),
                Minimum = 0, Maximum = 100
            };
            _txtLog = new TextBox
            {
                Location = new Point(16, 596),
                Size = new Size(712, 112),
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                Font = new Font("Consolas", 8.5f, FontStyle.Regular),
                BackColor = Color.FromArgb(18, 22, 28),
                ForeColor = Color.FromArgb(220, 232, 245)
            };
            Controls.AddRange(new Control[] { _lblStatus, _progressBar, _txtLog });
        }

        private void ScanHardwareAndPopulateUi()
        {
            _liveScannedProfile = HardwareScanner.ScanThisMachine(Log);
            ApplySelectedTargetProfile();
        }

        private void ApplySelectedTargetProfile()
        {
            if (_cmbTargetMode != null && _cmbTargetMode.SelectedIndex > 0 &&
                _cmbTargetMode.SelectedItem is TargetPresetItem preset)
            {
                _profile = preset.Factory();
                Log($"[MODO PRESET] Usando perfil offline: {preset.DisplayName}");
            }
            else
            {
                _profile = _liveScannedProfile ?? HardwareScanner.ScanThisMachine(Log);
            }

            var sb = new StringBuilder();
            sb.AppendLine($"Origen     : {_profile.BuildType} | Equipo: {_profile.Manufacturer} {_profile.Model} [Pack: {_profile.OemPack}]");
            sb.AppendLine($"Procesador : {_profile.CpuName} -> {_profile.CpuGenerationLabel} | SMBIOS: {_profile.RecommendedSmbios}");
            sb.AppendLine($"Gráficos   : {_profile.GraphicsDriver} | Intel iGPU: {(_profile.HasIntelIgpu ? _profile.IntelIgpuName : "No")} | AMD: {(_profile.HasSupportedAmdDgpu ? _profile.AmdDgpuName : "No")}");
            sb.AppendLine($"Audio/Red  : {_profile.AudioCodecName} (alcid={_profile.AudioLayoutId}) | Wi-Fi: {_profile.WifiType} | LAN: {_profile.EthernetDriver}");
            sb.AppendLine($"Periféricos: Touchpad={_profile.TouchpadBus} | TB4/USB4={(_profile.HasThunderbolt4Nhi ? "OpenUSB4 Activo" : "No")} | S3 BIOS={(_profile.SupportsS3Sleep ? "Sí" : "Solo S0ix")}");
            foreach (var n in _profile.Notes) sb.AppendLine($"  [INFO] {n}");
            foreach (var w in _profile.Warnings) sb.AppendLine($"  [AVISO] {w}");
            _txtHwSummary.Text = sb.ToString();

            if (_profile.CompatibilityLevel == "COMPATIBLE")
            {
                _lblCompatBadge.Text = "✅ HARDWARE 100 % COMPATIBLE — Listo para generación automática en 1 clic";
                _lblCompatBadge.ForeColor = Color.FromArgb(16, 128, 60);
            }
            else if (_profile.CompatibilityLevel == "WARNING")
            {
                _lblCompatBadge.Text = "⚠️ COMPATIBLE CON AVISOS — Revisa las notas detectadas abajo";
                _lblCompatBadge.ForeColor = Color.FromArgb(180, 105, 0);
            }
            else
            {
                _lblCompatBadge.Text = "❌ CPU NO SOPORTADO EN ESTA PC — Elige un Preset offline arriba si creas el USB para otro equipo";
                _lblCompatBadge.ForeColor = Color.FromArgb(190, 30, 30);
            }
            SetUiEnabled(!_isRunning);
        }

        private void Log(string msg)
        {
            if (InvokeRequired) { BeginInvoke(new Action<string>(Log), msg); return; }
            _txtLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {msg}{Environment.NewLine}");
        }

        private void SetProgress(int pct, string status)
        {
            if (InvokeRequired) { BeginInvoke(new Action<int, string>(SetProgress), pct, status); return; }
            _progressBar.Value = Math.Max(0, Math.Min(100, pct));
            _lblStatus.Text = status;
        }

        private void SetUiEnabled(bool en)
        {
            if (InvokeRequired) { BeginInvoke(new Action<bool>(SetUiEnabled), en); return; }
            _isRunning = !en;
            if (_cmbTargetMode != null) _cmbTargetMode.Enabled = en;
            _cmbUsb.Enabled = en;
            _btnRefresh.Enabled = en;
            _chkFormat.Enabled = en;
            _chkRecovery.Enabled = en;
            if (_cmbMacOsVersion != null) _cmbMacOsVersion.Enabled = en && _chkRecovery.Checked;
            _chkSmbios.Enabled = en;
            _chkMacApp.Enabled = en;
            bool okCpu = _profile != null && _profile.CompatibilityLevel != "UNSUPPORTED";
            _btnStart.Enabled = en && okCpu && _usbDisks.Count > 0;
            _btnExportEfi.Enabled = en && okCpu;
            _btnCancel.Enabled = !en;
        }

        private void RefreshUsbList()
        {
            _usbDisks.Clear();
            _cmbUsb.Items.Clear();
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Index, Model, Size, InterfaceType, PNPDeviceID FROM Win32_DiskDrive"))
                {
                    foreach (ManagementObject drive in s.Get())
                    {
                        string iface = Convert.ToString(drive["InterfaceType"]) ?? "";
                        string id = Convert.ToString(drive["PNPDeviceID"]);
                        if (!iface.Equals("USB", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(id)) continue;
                        long size = drive["Size"] != null ? Convert.ToInt64(drive["Size"]) : 0;
                        if (size < 1800L * 1024 * 1024) continue;
                        int idx = Convert.ToInt32(drive["Index"]);
                        var info = new UsbDiskInfo
                        {
                            Index = idx,
                            DeviceId = id,
                            Model = (Convert.ToString(drive["Model"]) ?? "USB").Trim(),
                            SizeBytes = size,
                            DriveLetter = FindDriveLetterForDisk(idx)
                        };
                        _usbDisks.Add(info);
                        _cmbUsb.Items.Add(info);
                    }
                }
            }
            catch (Exception ex) { Log("[ERROR] Listando USBs: " + ex.Message); }

            if (_usbDisks.Count > 0) _cmbUsb.SelectedIndex = 0;
            else { _cmbUsb.Items.Add("No se detectó memoria USB — conecta una y pulsa Refrescar"); _cmbUsb.SelectedIndex = 0; }
            SetUiEnabled(true);
        }

        private static string FindDriveLetterForDisk(int diskIndex)
        {
            try
            {
                using (var ps = new ManagementObjectSearcher($"ASSOCIATORS OF {{Win32_DiskDrive.DeviceID='\\\\.\\PHYSICALDRIVE{diskIndex}'}} WHERE AssocClass=Win32_DiskDriveToDiskPartition"))
                {
                    foreach (ManagementObject part in ps.Get())
                    {
                        string pid = Convert.ToString(part["DeviceID"]);
                        using (var ls = new ManagementObjectSearcher($"ASSOCIATORS OF {{Win32_DiskPartition.DeviceID='{pid}'}} WHERE AssocClass=Win32_LogicalDiskToPartition"))
                        {
                            foreach (ManagementObject ld in ls.Get())
                            {
                                string devId = Convert.ToString(ld["DeviceID"]);
                                if (!string.IsNullOrEmpty(devId)) return devId + "\\";
                            }
                        }
                    }
                }
            }
            catch { }
            return "";
        }

        private async Task RunUsbBuildAsync(bool exportOnly)
        {
            if (Assembly.GetExecutingAssembly().GetManifestResourceStream("payload-universal.zip") == null)
            {
                MessageBox.Show("Falta payload-universal.zip embebido. Descarga el release oficial de GitHub.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (_profile.GraphicsReview && !exportOnly)
            {
                MessageBox.Show(_profile.GraphicsEvidence + "\nPCI sin confirmar. Usa Exportar EFI para revisar el perfil VESA.");
                return;
            }
            string targetRoot = "";
            UsbDiskInfo disk = null;
            if (exportOnly)
            {
                using (var fbd = new FolderBrowserDialog { Description = "Elige la carpeta donde exportar el EFI personalizado + machine-profile.json" })
                {
                    if (fbd.ShowDialog() != DialogResult.OK) return;
                    targetRoot = fbd.SelectedPath;
                }
            }
            else
            {
                if (_cmbUsb.SelectedIndex < 0 || _cmbUsb.SelectedIndex >= _usbDisks.Count) return;
                disk = _usbDisks[_cmbUsb.SelectedIndex];
                string msg = _chkFormat.Checked
                    ? $"Se borrarán TODOS los datos de:\n  {disk}\n\nSe generará un EFI OpenCore 1.0.8 personalizado para {_profile.CpuGenerationLabel} ({_profile.RecommendedSmbios}) y se preparará el USB completo.\n\n¿Continuar?"
                    : $"Se actualizará el EFI personalizado en {disk} sin formatear.\n\n¿Continuar?";
                if (MessageBox.Show(msg, "Confirmar", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                targetRoot = disk.DriveLetter;
            }

            SetUiEnabled(false);
            _cts = new CancellationTokenSource();
            var ct = _cts.Token;
            string tempDir = Path.Combine(Path.GetTempPath(), "uni-hack-" + Guid.NewGuid().ToString("N").Substring(0, 8));

            try
            {
                Directory.CreateDirectory(tempDir);

                SetProgress(15, "Paso 1/5: Extrayendo biblioteca universal OpenCore 1.0.8 + kexts + SSDTs...");
                await Task.Run(() =>
                {
                    using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload-universal.zip"))
                    using (var z = new ZipArchive(s, ZipArchiveMode.Read))
                        z.ExtractToDirectory(tempDir);
                }, ct);

                SetProgress(35, $"Paso 2/5: Compilando EFI personalizado para {_profile.CpuGenerationLabel}...");
                string efiOut = Path.Combine(tempDir, "GeneratedEFI");
                bool generateSmbios = _chkSmbios.Checked;
                string serial = await Task.Run(() => OpenCoreBuilder.BuildPersonalizedEfi(
                    _profile,
                    tempDir,
                    efiOut,
                    Path.Combine(tempDir, "tools", "macserial.exe"),
                    Path.Combine(tempDir, "tools", "ocvalidate.exe"),
                    generateSmbios,
                    Log), ct);

                // Save machine-profile.json inside EFI/OC and USB root
                string profJson = _profile.ToJson();
                File.WriteAllText(Path.Combine(efiOut, "OC", "machine-profile.json"), profJson, new UTF8Encoding(false));


                // For USB first-boot install: if WhateverXe is used, make config-install.plist active as config.plist
                // and preserve full daily config as config-acelerado.plist (macOS app switches it automatically!)
                if (!exportOnly && _profile.RequiresGraphicsRootPatch)
                {
                    string ocDir = Path.Combine(efiOut, "OC");
                    File.Copy(Path.Combine(ocDir, "config.plist"), Path.Combine(ocDir, "config-acelerado.plist"), true);
                    File.Copy(Path.Combine(ocDir, "config-install.plist"), Path.Combine(ocDir, "config.plist"), true);
                    Log("[OK] Activado config-install.plist (VESA seguro) en el USB; config-acelerado.plist listo para Fase 1 en macOS.");
                }

                if (_chkMacApp.Checked && !File.Exists(Path.Combine(tempDir, "Universal Hackintosh Installer.app", "Contents", "MacOS", "UniversalHackintoshInstaller")))
                    throw new FileNotFoundException("Falta el instalador de macOS solicitado.");
                if (!File.Exists(Path.Combine(efiOut, "BOOT", "BOOTx64.efi")))
                    throw new FileNotFoundException("EFI incompleta.");
                if (!exportOnly && _chkRecovery.Checked)
                {
                    var selectedOs = (_cmbMacOsVersion?.SelectedItem as MacOsTarget) ?? MacOsTargets[0];
                    SetProgress(55, $"Paso 3/5: Descargando {selectedOs.Label} desde Apple...");
                    await DownloadMacRecoveryAsync(tempDir, selectedOs.BoardId, selectedOs.Label, ct);
                }

                ct.ThrowIfCancellationRequested();
                if (!exportOnly && _chkFormat.Checked)
                {
                    SetProgress(97, "Paso 4/5: Formateando USB en GPT + FAT32 (MACINSTALL)...");
                    targetRoot = await Task.Run(() => FormatUsbDisk(disk, ct), ct);
                    Log($"[OK] USB formateado en {targetRoot}");
                }
                else if (!exportOnly && (string.IsNullOrEmpty(targetRoot) || !Directory.Exists(targetRoot)))
                {
                    throw new InvalidOperationException("El USB seleccionado no tiene letra de unidad asignada. Marca la casilla 'Formatear USB' o asígnale una letra en Windows.");
                }

                if (!exportOnly)
                {
                    RequireUsb(disk);
                    if (!string.Equals(FindDriveLetterForDisk(disk.Index), targetRoot, StringComparison.OrdinalIgnoreCase))
                        throw new IOException("La letra del USB cambió.");
                }
                if (!exportOnly && _chkRecovery.Checked)
                {
                    string recovery = "com.apple.recovery.boot";
                    string from = Path.Combine(tempDir, recovery);
                    string to = Path.Combine(targetRoot, recovery);
                    SetProgress(98, "Copiando Recovery verificado al USB...");
                    CopyDir(from, to);
                    await Task.Run(() => ChunklistVerifier.Verify(
                        Path.Combine(to, "BaseSystem.dmg"), Path.Combine(to, "BaseSystem.chunklist"),
                        requireAppleRsaSignature: true, onChunkVerified: null), ct);
                }
                string live = Path.Combine(targetRoot, "EFI");
                string pending = live + ".pending-" + Guid.NewGuid().ToString("N");
                string backup = live + ".backup-" + Guid.NewGuid().ToString("N");
                CopyDir(efiOut, pending);
                ct.ThrowIfCancellationRequested();
                if (!exportOnly) RequireUsb(disk);
                if (Directory.Exists(live)) Directory.Move(live, backup);
                try { Directory.Move(pending, live); }
                catch
                {
                    if (Directory.Exists(backup) && !Directory.Exists(live)) Directory.Move(backup, live);
                    throw;
                }
                File.WriteAllText(Path.Combine(targetRoot, "machine-profile.json"), profJson, new UTF8Encoding(false));

                // The signed app reads its sibling EFI. Do not mutate sealed Resources.
                if (_chkMacApp.Checked)
                {
                    SetProgress(99, "Paso 5/5: Copiando app nativa 'Universal Hackintosh Installer.app'...");
                    string appSrc = Path.Combine(tempDir, "Universal Hackintosh Installer.app");
                    string appDst = Path.Combine(targetRoot, "Universal Hackintosh Installer.app");
                    if (Directory.Exists(appSrc))
                    {
                        string appPending = appDst + ".pending-" + Guid.NewGuid().ToString("N");
                        await Task.Run(() => CopyDir(appSrc, appPending), ct);
                        if (Directory.Exists(appDst))
                            Directory.Move(appDst, appDst + ".backup-" + Guid.NewGuid().ToString("N"));
                        Directory.Move(appPending, appDst);
                        Log("[OK] App sin modificar. Mantén la carpeta EFI junto a la aplicación.");
                    }
                }

                SetProgress(100, "¡COMPLETADO CON ÉXITO!");
                MessageBox.Show(
                    $"¡Listo en {targetRoot}!\n\n" +
                    $"Perfil: {_profile.CpuGenerationLabel} | SMBIOS: {_profile.RecommendedSmbios} ({serial})\n" +
                    $"Gráficos: {_profile.GraphicsDriver} | Audio: {_profile.AudioCodecName} (layout {_profile.AudioLayoutId})\n" +
                    $"Thunderbolt 4: {(_profile.HasThunderbolt4Nhi ? "OpenUSB4 incluido" : "No detectado")}\n\n" +
                    (_chkMacApp.Checked ? "Instalador macOS incluido." : "Exportación sin app de macOS."),
                    "¡EFI Universal Listo!", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (OperationCanceledException)
            {
                SetProgress(0, "Cancelado por el usuario.");
                Log("[CANCELADO]");
            }
            catch (Exception ex)
            {
                SetProgress(0, "Error en el proceso.");
                Log("[ERROR] " + ex.Message);
                MessageBox.Show("Error:\n\n" + ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
                SetUiEnabled(true);
                if (!exportOnly) RefreshUsbList();
            }
        }

        private static void RequireUsb(UsbDiskInfo disk)
        {
            using (var q = new ManagementObjectSearcher($"SELECT * FROM Win32_DiskDrive WHERE Index={disk.Index}"))
            {
                bool match = false;
                foreach (ManagementObject d in q.Get())
                    match = string.Equals(Convert.ToString(d["PNPDeviceID"]), disk.DeviceId, StringComparison.OrdinalIgnoreCase)
                        && Convert.ToString(d["InterfaceType"]) == "USB" && Convert.ToInt64(d["Size"]) == disk.SizeBytes;
                if (!match) throw new IOException("USB desconectado o reemplazado. Actualiza la lista.");
            }
            using (var q = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage",
                $"SELECT * FROM MSFT_Disk WHERE Number={disk.Index}"))
            {
                foreach (ManagementObject d in q.Get())
                    if (Equals(d["IsBoot"], false) && Equals(d["IsSystem"], false) &&
                        Equals(d["IsOffline"], false) && Equals(d["IsReadOnly"], false) &&
                        Convert.ToInt32(d["BusType"]) == 7) return;
            }
            throw new IOException("No se pudo confirmar un USB escribible ajeno al arranque y al sistema.");
        }

        private string FormatUsbDisk(UsbDiskInfo disk, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            bool limit = disk.SizeBytes > 28L * 1024 * 1024 * 1024;
            string partCmd = limit ? "create partition primary size=16384" : "create partition primary";
            string scriptPath = Path.Combine(Path.GetTempPath(), "uni_dp_" + Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllText(scriptPath, $"select disk {disk.Index}\r\nclean\r\nconvert gpt\r\n{partCmd}\r\nformat fs=fat32 quick label=\"MACINSTALL\"\r\nassign\r\nexit\r\n", Encoding.ASCII);
            try
            {
                ct.ThrowIfCancellationRequested();
                RequireUsb(disk);
                using (var proc = Process.Start(new ProcessStartInfo { FileName = Path.Combine(Environment.SystemDirectory, "diskpart.exe"), Arguments = $"/s \"{scriptPath}\"", UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true }))
                {
                    string o = proc.StandardOutput.ReadToEnd() + proc.StandardError.ReadToEnd();
                    proc.WaitForExit();
                    if (proc.ExitCode != 0) throw new Exception("diskpart falló:\n" + o);
                }
            }
            finally { try { File.Delete(scriptPath); } catch { } }

            for (int i = 0; i < 24; i++)
            {
                ct.ThrowIfCancellationRequested();
                Thread.Sleep(500);
                string l = FindDriveLetterForDisk(disk.Index);
                if (!string.IsNullOrEmpty(l) && Directory.Exists(l)) return l;
            }
            throw new Exception("Windows no asignó letra al USB tras formatear. Reconéctalo.");
        }

        private static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src))
            {
                if (Path.GetFileName(f).StartsWith("._")) continue;
                File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
            }
            foreach (string d in Directory.GetDirectories(src))
                CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
        }

        private static string RandomHexUpper(int chars)
        {
            byte[] b = new byte[(chars + 1) / 2];
            using (var r = RandomNumberGenerator.Create()) r.GetBytes(b);
            return BitConverter.ToString(b).Replace("-", "").Substring(0, chars);
        }

        private async Task DownloadMacRecoveryAsync(string usbRoot, string boardId, string osLabel, CancellationToken ct)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
            string cookie = await Task.Run(() =>
            {
                var req = (HttpWebRequest)WebRequest.Create("http://osrecovery.apple.com/");
                req.UserAgent = "InternetRecovery/1.0";
                req.KeepAlive = false;
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    foreach (string h in resp.Headers.GetValues("Set-Cookie") ?? new string[0])
                        foreach (string p in h.Split(new[] { "; ", ";", "," }, StringSplitOptions.RemoveEmptyEntries))
                            if (p.Trim().StartsWith("session=", StringComparison.OrdinalIgnoreCase)) return p.Trim();
                    throw new Exception("Apple no devolvió cookie de sesión.");
                }
            }, ct);

            var info = await Task.Run(() =>
            {
                byte[] body = Encoding.ASCII.GetBytes($"cid={RandomHexUpper(16)}\nsn={GenericMlb}\nbid={boardId}\nk={RandomHexUpper(64)}\nfg={RandomHexUpper(64)}\nos=latest");
                var req = (HttpWebRequest)WebRequest.Create("http://osrecovery.apple.com/InstallationPayload/RecoveryImage");
                req.Method = "POST";
                req.UserAgent = "InternetRecovery/1.0";
                req.ContentType = "text/plain";
                req.Headers.Add("Cookie", cookie);
                req.ContentLength = body.Length;
                using (var s = req.GetRequestStream()) s.Write(body, 0, body.Length);
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream()))
                {
                    var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        int i = line.IndexOf(':');
                        if (i > 0) d[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                    }
                    return d;
                }
            }, ct);

            string bootDir = Path.Combine(usbRoot, "com.apple.recovery.boot");
            Directory.CreateDirectory(bootDir);
            string chunklistPath = Path.Combine(bootDir, "BaseSystem.chunklist");
            string dmgPath = Path.Combine(bootDir, "BaseSystem.dmg");

            await DownloadFileAsync(info["CU"], info["CT"], chunklistPath, 56, 58, ct);
            await DownloadFileAsync(info["AU"], info["AT"], dmgPath, 58, 92, ct);

            SetProgress(93, $"Verificando firma RSA-2048 y bloques SHA-256 (CNKL) de {osLabel}...");
            try
            {
                await Task.Run(() => ChunklistVerifier.Verify(
                    dmgPath,
                    chunklistPath,
                    requireAppleRsaSignature: true,
                    onChunkVerified: (i, total) =>
                    {
                        if (i == total || i % 4 == 0)
                            SetProgress(93 + (int)(3.0 * i / Math.Max(1, total)),
                                $"Verificando integridad CNKL/SHA-256: bloque {i}/{total}...");
                    }), ct);
            }
            catch (Exception ex)
            {
                try { if (File.Exists(dmgPath)) File.Delete(dmgPath); } catch { }
                throw new Exception($"La verificación criptográfica CNKL/RSA-2048 de Apple detectó una descarga corrupta ({osLabel}) y eliminó BaseSystem.dmg para evitar fallos en la instalación.\n\nDetalle: {ex.Message}", ex);
            }

            Log($"[OK] {osLabel} Recovery descargado y verificado (CNKL RSA-2048 + SHA-256 100 % válido).");
        }

        private async Task DownloadFileAsync(string url, string token, string destPath, int pctStart, int pctEnd, CancellationToken ct)
        {
            await Task.Run(() =>
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "InternetRecovery/1.0";
                if (!string.IsNullOrEmpty(token)) req.Headers.Add("Cookie", "AssetToken=" + token);
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var rs = resp.GetResponseStream())
                using (var fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
                {
                    long total = resp.ContentLength, read = 0;
                    byte[] buf = new byte[65536];
                    int n;
                    var sw = Stopwatch.StartNew();
                    while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                    {
                        ct.ThrowIfCancellationRequested();
                        fs.Write(buf, 0, n);
                        read += n;
                        if (sw.ElapsedMilliseconds > 400 && total > 0)
                        {
                            int pct = pctStart + (int)((pctEnd - pctStart) * (double)read / total);
                            SetProgress(pct, $"Descargando {Path.GetFileName(destPath)}: {read / 1048576.0:F1} / {total / 1048576.0:F1} MB");
                            sw.Restart();
                        }
                    }
                }
            }, ct);
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        private static int RunSelfTestSuite(string stagedLibDir, string outDir)
        {
            AttachConsole(-1);
            Directory.CreateDirectory(outDir);
            var report = new StringBuilder();
            void LogLine(string s) { Console.WriteLine(s); report.AppendLine(s); }
            LogLine("=== OpenCore Universal AutoBuilder v2.2 C# Self-Test Matrix (CNKL + 8 Presets + 12 PCs x 3 = 36 Plists) ===");

            // 0. Cryptographic CNKL chunklist + RSA-2048 ModPow self-test
            ChunklistVerifier.RunSelfTest(LogLine);

            // 0b. Verify all 8 Offline Target Presets instantiate cleanly
            if (TargetPresets.All.Length != 8)
                throw new Exception($"FAIL: esperaba 8 TargetPresets, hay {TargetPresets.All.Length}");
            foreach (var preset in TargetPresets.All)
            {
                var pr = preset.Factory();
                if (pr.BuildType != "Built from Target Preset" || pr.CompatibilityLevel == "UNSUPPORTED")
                    throw new Exception($"FAIL Preset {preset.Id}: BuildType={pr.BuildType} Compat={pr.CompatibilityLevel}");
            }
            LogLine($"[PASS] All {TargetPresets.All.Length}/8 Offline Target Presets verified.");

            var testProfiles = new[]
            {
                new MachineProfile { Manufacturer="Dell Inc.", Model="Latitude 7470", OemPack="dell", IsLaptop=true, CpuGeneration="skylake", CpuGenerationLabel="Skylake", HasIntelIgpu=true, IntelIgpuDevId="1916", HasUnsupportedDgpu=true, UnsupportedDgpuName="NVIDIA 940MX", AudioCodecId="10EC0293", AudioCodecName="ALC293", AudioLayoutId=11, WifiType="intel", EthernetDriver="IntelMausi.kext", TouchpadBus="i2c_hid", HasNvme=true, DsdtScanned=true, DsdtHasPc00=false, DsdtHasAwac=false, DsdtHasGprw=true },
                new MachineProfile { Manufacturer="ASUSTeK", Model="ZenBook UX430", OemPack="asus", IsLaptop=true, CpuGeneration="kabylake", CpuGenerationLabel="Kaby Lake", HasIntelIgpu=true, IntelIgpuDevId="5916", AudioCodecId="10EC0294", AudioCodecName="ALC294", AudioLayoutId=11, WifiType="intel", TouchpadBus="i2c_hid", HasNvme=true, DsdtScanned=true, DsdtHasPc00=false, DsdtHasAwac=false },
                new MachineProfile { Manufacturer="Gigabyte", Model="Z390 AORUS", OemPack="generic_desktop", IsLaptop=false, CpuGeneration="coffeelake", CpuGenerationLabel="Coffee Lake", HasIntelIgpu=true, IntelIgpuDevId="3E98", HasSupportedAmdDgpu=true, AmdDgpuDevId="73FF", AmdDgpuNeedsPikera=true, AudioCodecId="10EC1220", AudioCodecName="ALC1220", AudioLayoutId=1, WifiType="broadcom", HasBroadcomBluetooth=true, EthernetDriver="IntelMausi.kext", TouchpadBus="none", HasNvme=true, DsdtScanned=true, DsdtHasPc00=false, DsdtHasAwac=true, DsdtHasPmcr=false },
                new MachineProfile { Manufacturer="HP", Model="EliteBook 840 G7", OemPack="hp", IsLaptop=true, IsHpLaptop=true, CpuGeneration="cometlake", CpuGenerationLabel="Comet Lake", HasIntelIgpu=true, IntelIgpuDevId="9B41", AudioCodecId="10EC0295", AudioCodecName="ALC295", AudioLayoutId=13, WifiType="intel", EthernetDriver="IntelMausi.kext", TouchpadBus="i2c_hid", HasNvme=true, DsdtScanned=true, DsdtHasPc00=false, DsdtHasAwac=true, DsdtHasGprw=true },
                new MachineProfile { Manufacturer="Lenovo", Model="IdeaPad S540", OemPack="generic_laptop", IsLaptop=true, CpuGeneration="icelake", CpuGenerationLabel="Ice Lake", HasIntelIgpu=true, IntelIgpuDevId="8A52", AudioCodecId="10EC0257", AudioCodecName="ALC257", AudioLayoutId=11, WifiType="intel", TouchpadBus="ps2", HasNvme=true, DsdtScanned=true, DsdtHasPc00=false, DsdtHasAwac=true },
                new MachineProfile { Manufacturer="LENOVO", Model="ThinkPad T14 Gen 2 (20W1S55C0M)", OemPack="lenovo_thinkpad", IsLaptop=true, IsThinkPadT14Gen2=true, CpuGeneration="tigerlake", CpuGenerationLabel="Tiger Lake", HasIntelIgpu=true, IntelIgpuDevId="9A49", AudioCodecId="10EC0257", AudioCodecName="ALC257", AudioLayoutId=97, HasIntelSstDmic=true, WifiType="intel", HasIntelBluetooth=true, EthernetDriver="IntelMausi.kext", TouchpadBus="smbus_synaptics", HasThunderbolt4Nhi=true, ThunderboltNhiIds=new List<string>{"9A1B","9A1D"}, HasNvme=true, HasSkHynixPc711=true, CardReaderType="realtek", DsdtScanned=true, DsdtHasPc00=true, DsdtHasAwac=true, DsdtHasGprw=true },
                new MachineProfile { Manufacturer="Dell Inc.", Model="XPS 13 9310", OemPack="dell", IsLaptop=true, CpuGeneration="tigerlake", CpuGenerationLabel="Tiger Lake", HasIntelIgpu=true, IntelIgpuDevId="9A49", HasUnsupportedDgpu=true, UnsupportedDgpuName="NVIDIA MX450", AudioCodecId="10EC0289", AudioCodecName="ALC289", AudioLayoutId=11, WifiType="intel", TouchpadBus="i2c_hid", HasThunderbolt4Nhi=true, ThunderboltNhiIds=new List<string>{"9A1B"}, HasNvme=true, DsdtScanned=true, DsdtHasPc00=true, DsdtHasAwac=true },
                new MachineProfile { Manufacturer="ASUS", Model="ROG Z590", OemPack="asus", IsLaptop=false, CpuGeneration="rocketlake", CpuGenerationLabel="Rocket Lake", HasIntelIgpu=false, HasSupportedAmdDgpu=true, AmdDgpuDevId="73BF", AmdDgpuNeedsPikera=true, AudioCodecId="10EC1220", AudioCodecName="ALC1220", AudioLayoutId=1, WifiType="intel", EthernetDriver="AppleIGC.kext", TouchpadBus="none", HasNvme=true, DsdtScanned=true, DsdtHasPc00=true, DsdtHasAwac=true },
                new MachineProfile { Manufacturer="Beelink", Model="EQ12 N100", OemPack="generic_desktop", IsLaptop=false, CpuGeneration="alderlake_n", CpuGenerationLabel="Alder Lake-N", HasIntelIgpu=true, IntelIgpuDevId="46D1", AudioCodecId="10EC0897", AudioCodecName="ALC897", AudioLayoutId=11, WifiType="intel", EthernetDriver="LucyRTL8125Ethernet.kext", TouchpadBus="none", HasNvme=true, DsdtScanned=true, DsdtHasPc00=true, DsdtHasAwac=true },
                new MachineProfile { Manufacturer="MSI", Model="PRO Z790-A", OemPack="generic_desktop", IsLaptop=false, CpuGeneration="raptorlake", CpuGenerationLabel="Raptor Lake", HasIntelIgpu=false, HasSupportedAmdDgpu=true, AmdDgpuDevId="73FF", AmdDgpuNeedsPikera=true, AudioCodecId="10EC0897", AudioCodecName="ALC897", AudioLayoutId=11, WifiType="intel", EthernetDriver="LucyRTL8125Ethernet.kext", HasThunderbolt4Nhi=true, ThunderboltNhiIds=new List<string>{"A73E"}, TouchpadBus="none", HasNvme=true, DsdtScanned=true, DsdtHasPc00=true, DsdtHasAwac=true },
                new MachineProfile { Manufacturer="HP", Model="Spectre x360 14 (Alder Lake)", OemPack="hp", IsLaptop=true, IsHpLaptop=true, CpuGeneration="alderlake", CpuGenerationLabel="Alder Lake Hybrid", HasIntelIgpu=true, IntelIgpuDevId="46A6", AudioCodecId="10EC0287", AudioCodecName="ALC287", AudioLayoutId=21, WifiType="intel", HasIntelBluetooth=true, TouchpadBus="i2c_hid", HasThunderbolt4Nhi=true, ThunderboltNhiIds=new List<string>{"463E"}, HasNvme=true, DsdtScanned=true, DsdtHasPc00=true, DsdtHasAwac=true, DsdtHasGprw=true },
                new MachineProfile { Manufacturer="ASRock", Model="Z790 Steel Legend (Fenvi T919)", OemPack="generic_desktop", IsLaptop=false, CpuGeneration="raptorlake", CpuGenerationLabel="Raptor Lake", HasIntelIgpu=false, HasSupportedAmdDgpu=true, AmdDgpuDevId="73BF", AmdDgpuNeedsPikera=true, AudioCodecId="10EC1220", AudioCodecName="ALC1220", AudioLayoutId=1, WifiType="broadcom", HasBroadcomBluetooth=true, EthernetDriver="LucyRTL8125Ethernet.kext", TouchpadBus="none", HasNvme=true, DsdtScanned=true, DsdtHasPc00=true, DsdtHasAwac=true }
            };

            string macserial = Path.Combine(stagedLibDir, "tools", "macserial.exe");
            string ocval = Path.Combine(stagedLibDir, "tools", "ocvalidate.exe");
            bool expectFwSettings = File.Exists(Path.Combine(stagedLibDir, "opencore", "OC", "Drivers", "FirmwareSettingsEntry.efi"));
            bool expectControlMsr = File.Exists(Path.Combine(stagedLibDir, "opencore", "OC", "Tools", "ControlMsrE2.efi"));
            bool expectOpenShell = File.Exists(Path.Combine(stagedLibDir, "opencore", "OC", "Tools", "OpenShell.efi"));

            int idx = 0;
            foreach (var prof in testProfiles)
            {
                idx++;
                HardwareScanner.ClassifyCompatibility(prof);
                string efiDir = Path.Combine(outDir, $"pc{idx:D2}_{prof.CpuGeneration}");
                if (Directory.Exists(efiDir)) Directory.Delete(efiDir, true);
                OpenCoreBuilder.BuildPersonalizedEfi(prof, stagedLibDir, efiDir, macserial, ocval, true, m => LogLine($"  [{prof.CpuGeneration}] {m}"));

                string cfgPath = Path.Combine(efiDir, "OC", "config.plist");
                string xml = File.ReadAllText(cfgPath);
                if (xml.Contains("WhateverXe.kext") && xml.Contains("WhateverGreen.kext"))
                    throw new Exception($"FAIL {prof.Model}: Both WhateverXe and WhateverGreen present!");
                if (prof.CpuGeneration == "tigerlake" && !xml.Contains("5QYHAAAAAAAAAAAAAAAAAA=="))
                    throw new Exception($"FAIL {prof.Model}: Missing Tiger Lake Ice Lake Cpuid1Data (E5060700...)!");
                if ((prof.CpuGeneration == "rocketlake" || prof.CpuGeneration == "alderlake_n" || prof.CpuGeneration == "alderlake" || prof.CpuGeneration == "raptorlake") && !xml.Contains("VQYKAAAAAAAAAAAAAAAAAA=="))
                    throw new Exception($"FAIL {prof.Model}: Missing Comet Lake Cpuid1Data (55060A00...)!");
                if (!xml.Contains($"alcid={prof.AudioLayoutId}"))
                    throw new Exception($"FAIL {prof.Model}: Missing alcid={prof.AudioLayoutId} in boot-args!");
                if (prof.TouchpadBus == "ps2" && !File.Exists(Path.Combine(efiDir, "OC", "Kexts", "VoodooPS2Controller.kext", "Contents", "PlugIns", "VoodooInput.kext", "Contents", "Info.plist")))
                    throw new Exception($"FAIL {prof.Model}: VoodooPS2Controller missing VoodooInput.kext!");
                if (prof.IsThinkPadT14Gen2 && !xml.Contains("X1dBSwk="))
                    throw new Exception($"FAIL {prof.Model}: Missing _WAK -> ZWAK ACPI patch for SSDT-WAK.aml!");
                if (!xml.Contains("<string>PureMinimal</string>"))
                    throw new Exception($"FAIL {prof.Model}: PickerVariant is not PureMinimal!");

                // v2.2 OCLP #Revision & NVRAM Telemetry assertions
                if (!xml.Contains("<key>#Revision</key>") || !xml.Contains("<key>AutoBuilder-Version</key>") || !xml.Contains("<string>2.3.0-preview</string>"))
                    throw new Exception($"FAIL {prof.Model}: Missing #Revision or AutoBuilder-Version 2.3.0-preview!");

                // Skylake laptop framebuffer (00001659) + AAPL,GfxYTile + FeatureUnlock
                if (prof.CpuGeneration == "skylake" && prof.IsLaptop)
                {
                    if (!xml.Contains("<key>AAPL,GfxYTile</key>"))
                        throw new Exception($"FAIL {prof.Model}: Missing AAPL,GfxYTile on Skylake laptop!");
                    if (!xml.Contains("AAAWWQ==")) // 00001659 in Base64
                        throw new Exception($"FAIL {prof.Model}: Skylake laptop AAPL,ig-platform-id is not 00001659!");
                    if (!xml.Contains("FeatureUnlock.kext"))
                        throw new Exception($"FAIL {prof.Model}: Missing FeatureUnlock.kext on Skylake!");
                }

                // OCLP Broadcom Modern Wireless Zero-SSV stack assertions
                if (prof.WifiType == "broadcom")
                {
                    foreach (var reqBrcm in new[] {
                        "AMFIPass.kext", "LegacyWiFiCompat.kext", "IOSkywalkFamily.kext",
                        "IO80211FamilyLegacy.kext", "AirPortBrcmNIC.kext", "AirportBrcmFixup.kext",
                        "com.apple.iokit.IOSkywalkFamily", "brcmfx-country=#a", "AwgAAA=="
                    })
                    {
                        if (!xml.Contains(reqBrcm))
                            throw new Exception($"FAIL {prof.Model}: Broadcom Modern Wireless missing '{reqBrcm}'!");
                    }
                }

                // Innie.kext on MacPro7,1 with NVMe
                if (prof.RecommendedSmbios == "MacPro7,1" && prof.HasNvme && !xml.Contains("Innie.kext"))
                    throw new Exception($"FAIL {prof.Model}: Missing Innie.kext on MacPro7,1 with NVMe!");

                // OpenCorePkg 1.0.8 auxiliary driver & tools existence
                if (expectFwSettings && (!File.Exists(Path.Combine(efiDir, "OC", "Drivers", "FirmwareSettingsEntry.efi")) || !xml.Contains("FirmwareSettingsEntry.efi")))
                    throw new Exception($"FAIL {prof.Model}: FirmwareSettingsEntry.efi missing from EFI/OC/Drivers or config!");
                if (expectControlMsr && (!File.Exists(Path.Combine(efiDir, "OC", "Tools", "ControlMsrE2.efi")) || !xml.Contains("ControlMsrE2.efi")))
                    throw new Exception($"FAIL {prof.Model}: ControlMsrE2.efi missing from EFI/OC/Tools or config!");
                if (expectOpenShell && (!File.Exists(Path.Combine(efiDir, "OC", "Tools", "OpenShell.efi")) || !xml.Contains("OpenShell.efi")))
                    throw new Exception($"FAIL {prof.Model}: OpenShell.efi missing from EFI/OC/Tools or config!");

                var doc = System.Xml.Linq.XDocument.Load(cfgPath);
                var rootDict = doc.Root.Element("dict");
                Func<System.Xml.Linq.XElement, string, System.Xml.Linq.XElement> getChild = (d, k) =>
                    d.Elements("key").First(e => e.Value == k).ElementsAfterSelf().First();

                foreach (var amlDict in getChild(getChild(rootDict, "ACPI"), "Add").Elements("dict"))
                {
                    string aml = getChild(amlDict, "Path").Value;
                    if (!File.Exists(Path.Combine(efiDir, "OC", "ACPI", aml)))
                        throw new Exception($"FAIL {prof.Model}: Missing ACPI file {aml}!");
                }
                int voodooInputCount = 0;
                foreach (var kDict in getChild(getChild(rootDict, "Kernel"), "Add").Elements("dict"))
                {
                    string bp = getChild(kDict, "BundlePath").Value;
                    string ep = getChild(kDict, "ExecutablePath").Value;
                    string pp = getChild(kDict, "PlistPath").Value;
                    if (bp.EndsWith("VoodooInput.kext", StringComparison.OrdinalIgnoreCase)) voodooInputCount++;
                    string fullBundle = Path.Combine(efiDir, "OC", "Kexts", bp.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(Path.Combine(fullBundle, pp.Replace('/', Path.DirectorySeparatorChar))))
                        throw new Exception($"FAIL {prof.Model}: Missing kext plist {bp}/{pp}!");
                    if (!string.IsNullOrEmpty(ep) && !File.Exists(Path.Combine(fullBundle, ep.Replace('/', Path.DirectorySeparatorChar))))
                        throw new Exception($"FAIL {prof.Model}: Missing kext executable {bp}/{ep}!");
                }
                if (voodooInputCount > 1)
                    throw new Exception($"FAIL {prof.Model}: Duplicate VoodooInput.kext ({voodooInputCount})!");

                LogLine($"[PASS {idx}/12] {prof.Manufacturer} {prof.Model} ({prof.CpuGeneration}, {prof.RecommendedSmbios}, {prof.GraphicsDriver}, Wi-Fi={prof.WifiType}) — 3/3 ocvalidate + all files verified!");
            }
            LogLine("ALL 12/12 PROFILES (36/36 CONFIGS) PASSED C# SELF-TEST!");
            File.WriteAllText(Path.Combine(outDir, "self-test-report.txt"), report.ToString(), new UTF8Encoding(false));
            return 0;
        }

        [STAThread]
        private static int Main(string[] args)
        {
            if (args != null && args.Length >= 3 && args[0].Equals("--self-test", StringComparison.OrdinalIgnoreCase))
            {
                try { return RunSelfTestSuite(args[1], args[2]); }
                catch (Exception ex)
                {
                    AttachConsole(-1);
                    Console.Error.WriteLine("[SELF-TEST ERROR] " + ex);
                    try { File.WriteAllText(Path.Combine(args[2], "self-test-error.txt"), ex.ToString()); } catch { }
                    return 1;
                }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }
    }
}
