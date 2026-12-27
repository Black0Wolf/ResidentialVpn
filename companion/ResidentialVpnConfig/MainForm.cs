using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ResidentialVpnConfig;

public sealed class MainForm : Form
{
    private const int DefaultPort = 1080;

    private readonly SettingsStore _store = new(AppPaths.SettingsFile);
    private CompanionState _state = CompanionState.Load(AppPaths.CompanionStateFile);
    private bool _loadingUi;

    // ---- controls -----------------------------------------------------------

    private readonly Label _configPathLabel = new();
    private readonly NumericUpDown _portInput = new();
    private readonly ComboBox _keyInput = new();
    private readonly CheckBox _useProxyPortCheck = new();
    private readonly Button _savePortButton = new();
    private readonly Button _clearPortButton = new();

    private readonly CheckBox _systemProxyCheck = new();
    private readonly Label _currentProxyLabel = new();
    private readonly Button _refreshProxyButton = new();
    private readonly Button _restoreProxyButton = new();

    private readonly TextBox _log = new();

    public MainForm()
    {
        Text = "Residential VPN — local settings";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(620, 700);
        Size = new Size(660, 720);
        Font = new Font("Segoe UI", 9F);
        BackColor = SystemColors.Window;
        AutoScaleMode = AutoScaleMode.Dpi;

        BuildUi();
        LoadFromDisk();
    }

    // ---- UI -----------------------------------------------------------------

    private void BuildUi()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            Padding = new Padding(16, 14, 16, 12),
            AutoSize = false
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));  // title
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));  // path
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));  // port group
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));  // proxy group
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));  // log label
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // log box
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));  // footer

        var title = new Label
        {
            Text = "Residential VPN — local settings",
            Font = new Font("Segoe UI Semibold", 13F),
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 2)
        };
        root.Controls.Add(title);

        _configPathLabel.AutoSize = true;
        _configPathLabel.ForeColor = SystemColors.GrayText;
        _configPathLabel.Margin = new Padding(0, 0, 0, 12);
        root.Controls.Add(_configPathLabel);

        root.Controls.Add(BuildPortGroup());
        root.Controls.Add(BuildProxyGroup());

        var logLabel = new Label
        {
            Text = "Log",
            AutoSize = true,
            Margin = new Padding(0, 12, 0, 4)
        };
        root.Controls.Add(logLabel);

        _log.Multiline = true;
        _log.ReadOnly = true;
        _log.ScrollBars = ScrollBars.Vertical;
        _log.Dock = DockStyle.Fill;
        _log.Font = new Font("Consolas", 8.5F);
        _log.BackColor = SystemColors.Window;
        root.Controls.Add(_log);

        var footer = new FlowLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Margin = new Padding(0, 10, 0, 0)
        };

        var openFolder = new Button { Text = "Open config folder", AutoSize = true, Margin = new Padding(0, 0, 8, 0) };
        openFolder.Click += (_, _) => OpenFolder();
        footer.Controls.Add(openFolder);

        var reload = new Button { Text = "Reload", AutoSize = true, Margin = new Padding(0, 0, 8, 0) };
        reload.Click += (_, _) => LoadFromDisk();
        footer.Controls.Add(reload);

        var launch = new Button { Text = "Launch Residential VPN", AutoSize = true };
        launch.Click += (_, _) => LaunchApp();
        footer.Controls.Add(launch);

        root.Controls.Add(footer);

        Controls.Add(root);
    }

    private GroupBox BuildPortGroup()
    {
        var box = new GroupBox
        {
            Text = "Local proxy port",
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            Padding = new Padding(12, 10, 12, 12),
            Margin = new Padding(0, 0, 0, 10)
        };

        var grid = new TableLayoutPanel
        {
            ColumnCount = 3,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var portLabel = new Label { Text = "Port", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 8, 0) };
        grid.Controls.Add(portLabel, 0, 0);

        _portInput.Minimum = 1;
        _portInput.Maximum = 65535;
        _portInput.Value = DefaultPort;
        _portInput.Width = 100;
        _portInput.Margin = new Padding(0, 3, 8, 0);
        grid.Controls.Add(_portInput, 1, 0);

        var hint = new Label
        {
            Text = "1–65535. Ports below 1024 may need administrator rights.",
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 6, 0, 0)
        };
        grid.Controls.Add(hint, 2, 0);

        var keyLabel = new Label
        {
            Text = "Key name",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 12, 8, 0)
        };
        grid.Controls.Add(keyLabel, 0, 1);

        _keyInput.DropDownStyle = ComboBoxStyle.DropDown;
        _keyInput.Width = 200;
        _keyInput.Margin = new Padding(0, 9, 8, 0);
        _keyInput.Items.AddRange(new object[]
        {
            "localProxyPort", "proxyPort", "port", "requestedPort", "localPort"
        });
        grid.Controls.Add(_keyInput, 1, 1);

        _useProxyPortCheck.Text = "Reuse this port for the Windows system proxy below";
        _useProxyPortCheck.AutoSize = true;
        _useProxyPortCheck.Checked = true;
        _useProxyPortCheck.Anchor = AnchorStyles.Left;
        _useProxyPortCheck.Margin = new Padding(0, 9, 0, 0);
        grid.Controls.Add(_useProxyPortCheck, 2, 1);

        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 12, 0, 0),
            WrapContents = true
        };
        _savePortButton.Text = "Save port to settings.json";
        _savePortButton.AutoSize = true;
        _savePortButton.Margin = new Padding(0, 0, 8, 0);
        _savePortButton.Click += (_, _) => SavePort();
        buttons.Controls.Add(_savePortButton);

        _clearPortButton.Text = "Remove key";
        _clearPortButton.AutoSize = true;
        _clearPortButton.Click += (_, _) => ClearPort();
        buttons.Controls.Add(_clearPortButton);

        grid.SetColumnSpan(buttons, 3);
        grid.Controls.Add(buttons, 0, 2);

        box.Controls.Add(grid);
        return box;
    }

    private GroupBox BuildProxyGroup()
    {
        var box = new GroupBox
        {
            Text = "Windows system proxy",
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            Padding = new Padding(12, 10, 12, 12),
            Margin = new Padding(0, 0, 0, 4)
        };

        var stack = new TableLayoutPanel
        {
            ColumnCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill
        };

        _systemProxyCheck.Text = "Set as the Windows system proxy (127.0.0.1:<port>)";
        _systemProxyCheck.AutoSize = true;
        _systemProxyCheck.Margin = new Padding(0, 0, 0, 8);
        _systemProxyCheck.CheckedChanged += (_, _) => OnSystemProxyToggled();
        stack.Controls.Add(_systemProxyCheck);

        _currentProxyLabel.AutoSize = true;
        _currentProxyLabel.Font = new Font("Consolas", 8.5F);
        _currentProxyLabel.ForeColor = SystemColors.ControlText;
        _currentProxyLabel.Margin = new Padding(0, 0, 0, 8);
        stack.Controls.Add(_currentProxyLabel);

        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = true };

        _refreshProxyButton.Text = "Refresh";
        _refreshProxyButton.AutoSize = true;
        _refreshProxyButton.Margin = new Padding(0, 0, 8, 0);
        _refreshProxyButton.Click += (_, _) => RefreshProxyState(log: true);
        buttons.Controls.Add(_refreshProxyButton);

        _restoreProxyButton.Text = "Restore previous proxy";
        _restoreProxyButton.AutoSize = true;
        _restoreProxyButton.Click += (_, _) => RestoreProxy();
        buttons.Controls.Add(_restoreProxyButton);

        stack.Controls.Add(buttons);
        box.Controls.Add(stack);
        return box;
    }

    // ---- behaviour ----------------------------------------------------------

    private void LoadFromDisk()
    {
        _loadingUi = true;
        try
        {
            _configPathLabel.Text = "settings.json: " + _store.Path
                                    + (_store.Exists ? "" : "   (not found — it will be created)");

            var doc = _store.Load(out var error);
            if (error is not null) Log("WARNING: " + error);
            else if (_store.Exists) Log("Loaded settings.json (" + _store.Keys.Count + " keys: " + string.Join(", ", _store.Keys) + ").");

            var found = SettingsStore.ReadPort(doc, _state.PortKey);
            var port = found ?? _state.LastPort ?? DefaultPort;
            if (port is >= 1 and <= 65535) _portInput.Value = port;

            _keyInput.Text = _state.PortKey;
            if (found is null)
                Log("No \"" + _state.PortKey + "\" value in settings.json; showing " + _portInput.Value + " as the value to write.");

            RefreshProxyState(log: false);
        }
        finally
        {
            _loadingUi = false;
        }
    }

    private void SavePort()
    {
        var key = _keyInput.Text.Trim();
        if (key.Length == 0)
        {
            Warn("Enter a key name for the port value.");
            return;
        }

        var port = (int)_portInput.Value;
        var doc = _store.Load(out var loadError);
        if (loadError is not null)
        {
            if (!Confirm("settings.json could not be read cleanly:\n\n" + loadError + "\n\nWrite anyway? The result may replace the existing file."))
                return;
        }

        _store.SavePort(doc, key, port, out var error);
        if (error is not null)
        {
            Warn(error);
            return;
        }

        _state.PortKey = key;
        _state.LastPort = port;
        _state.Save(AppPaths.CompanionStateFile);

        Log("Wrote \"" + key + "\": " + port + " to " + _store.Path + ".");

        if (_useProxyPortCheck.Checked && _systemProxyCheck.Checked)
            ApplySystemProxy(port);

        LoadFromDisk();
    }

    private void ClearPort()
    {
        var key = _keyInput.Text.Trim();
        if (key.Length == 0) return;

        var doc = _store.Load(out _);
        if (!doc.ContainsKey(key))
        {
            Log("settings.json has no \"" + key + "\" value; nothing to remove.");
            return;
        }

        if (!Confirm("Remove \"" + key + "\" from settings.json?")) return;

        _store.SavePort(doc, key, null, out var error);
        if (error is not null) { Warn(error); return; }

        Log("Removed \"" + key + "\" from settings.json.");
        LoadFromDisk();
    }

    private void OnSystemProxyToggled()
    {
        if (_loadingUi) return;

        if (_systemProxyCheck.Checked)
            ApplySystemProxy((int)_portInput.Value);
        else
            DisableSystemProxy();
    }

    private void ApplySystemProxy(int port)
    {
        if (!File.Exists(AppPaths.ProxyBackupFile))
        {
            SystemProxy.SaveBackup(AppPaths.ProxyBackupFile, out var backupError);
            if (backupError is not null) Log("WARNING: " + backupError);
            else
            {
                _state.ProxyBackupTaken = true;
                _state.Save(AppPaths.CompanionStateFile);
                Log("Saved the previous proxy settings to " + AppPaths.ProxyBackupFile + ".");
            }
        }

        SystemProxy.ApplyToLocalPort(port, out var error);
        if (error is not null)
        {
            ShowError(error);
        }
        else
        {
            Log("System proxy set to 127.0.0.1:" + port + " (ProxyEnable = 1).");
        }

        SyncProxyCheckbox();
        RefreshProxyState(log: false);
    }

    private void DisableSystemProxy()
    {
        if (SystemProxy.HasBackup(AppPaths.ProxyBackupFile))
        {
            SystemProxy.RestoreBackup(AppPaths.ProxyBackupFile, out var restoreError);
            if (restoreError is not null) Log("WARNING: " + restoreError);
            else Log("Restored the previous proxy settings from the backup.");
        }
        else
        {
            SystemProxy.Disable(out var error);
            if (error is not null) Log("WARNING: " + error);
            else Log("System proxy disabled (ProxyEnable = 0). No backup was available to restore.");
        }

        RefreshProxyState(log: false);
    }

    private void RestoreProxy()
    {
        if (!SystemProxy.HasBackup(AppPaths.ProxyBackupFile))
        {
            Log("No backup at " + AppPaths.ProxyBackupFile + " — nothing to restore.");
            return;
        }

        SystemProxy.RestoreBackup(AppPaths.ProxyBackupFile, out var error);
        if (error is not null) { ShowError(error); return; }

        Log("Restored the proxy settings that were in place before this tool ran.");
        try { File.Delete(AppPaths.ProxyBackupFile); } catch (Exception) { /* keep going */ }

        SyncProxyCheckbox();
        RefreshProxyState(log: false);
    }

    private void RefreshProxyState(bool log)
    {
        var snapshot = SystemProxy.Read();
        _currentProxyLabel.Text = SystemProxy.Describe(snapshot);
        SyncProxyCheckbox();

        if (log) Log("Read the current Windows proxy settings.");
    }

    private void SyncProxyCheckbox()
    {
        var wasLoading = _loadingUi;
        _loadingUi = true;
        var snapshot = SystemProxy.Read();
        _systemProxyCheck.Checked = snapshot.ProxyEnable
                                    && snapshot.ProxyServer is not null
                                    && snapshot.ProxyServer.StartsWith("127.0.0.1:", StringComparison.Ordinal);
        _restoreProxyButton.Enabled = SystemProxy.HasBackup(AppPaths.ProxyBackupFile);
        _loadingUi = wasLoading;
    }

    private void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDirectory);
            Process.Start(new ProcessStartInfo
            {
                FileName = AppPaths.DataDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Warn("Could not open the folder: " + ex.Message);
        }
    }

    private void LaunchApp()
    {
        string[] candidates =
        {
            @"%LOCALAPPDATA%\ResidentialVpn\current\residential_vpn.exe",
            @"%LOCALAPPDATA%\ResidentialVpn\Residential VPN.exe",
            @"%LOCALAPPDATA%\Programs\ResidentialVpn\current\residential_vpn.exe"
        };

        foreach (var raw in candidates)
        {
            var path = Environment.ExpandEnvironmentVariables(raw);
            if (!File.Exists(path)) continue;

            try
            {
                Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
                Log("Started " + path + ".");
                return;
            }
            catch (Exception ex)
            {
                Warn("Could not start the app: " + ex.Message);
                return;
            }
        }

        Log("Could not find residential_vpn.exe in the usual install locations.");
    }

    // ---- helpers ------------------------------------------------------------

    private void Log(string message)
    {
        _log.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + message + Environment.NewLine);
    }

    private void Warn(string message)
    {
        Log(message);
        MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private void ShowError(string message)
    {
        Log("ERROR: " + message);
        MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    private bool Confirm(string message) =>
        MessageBox.Show(this, message, Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;
}
