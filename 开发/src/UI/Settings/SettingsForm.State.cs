using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeviceBattery
{
    internal sealed partial class SettingsForm : Form
    {
        // ---------------- 读取 / 写回 ----------------

        private void LoadValues()
        {
            _loading = true;
            try
            {
                SettingsData current = AppSettings.Current;
                _autoStart.Checked = AutoStart.IsEnabled();
                _startWithPanel.Checked = current.StartWithPanel;
                _history.Checked = current.HistoryEnabled;

                _theme.SelectedIndex = ThemeModeIndex(current.ThemeMode);
                _configPath.Text = "配置文件：" + AppSettings.SettingsPath;

                _displayMode.SelectedIndex = DisplayModeIndex(current.DisplayMode);
                _iconDevice.SelectedIndex = IconDeviceIndex(current.IconDevice);
                _digitSize.SelectedIndex = DigitIndex(current.DigitPercent);
                _iconStyle.SelectedIndex = IconStyleIndex(current.IconStyle);
                _iconFont.SelectedIndex = AppSettings.IconFontIndex(current.IconFont);
                _autoColor.Checked = current.AutoColor;
                _iconLayout.SelectedIndex = AppSettings.IconLayoutIndex(current.TrayIconLayout);
                _showVoltage.Checked = current.ShowVoltage;
                _allowVoltageEstimate.Checked = current.AllowVoltageEstimate;
                _taskbarWidget.Checked = current.TaskbarWidgetEnabled;
                _taskbarSingle.Checked = current.TaskbarSingleDevice;
                _taskbarBrand.Checked = current.TaskbarBrandColors;
                _taskbarHideOccluded.Checked = current.HideWidgetWhenTaskbarHidden;
                _taskbarOffset.Value = Math.Max(_taskbarOffset.Minimum,
                    Math.Min(_taskbarOffset.Maximum, current.TaskbarOffsetX));
                UpdateColorButton();

                _interval.SelectedIndex = IntervalIndex(current.RefreshMinutes);
                _pauseIdle.Checked = current.PauseWhenIdle;
                UpdateNextRead();

                _lowWarn.Checked = current.LowBatteryWarning;
                LoadWarnLevels(current.WarnLevels);
                _dnd.Checked = current.DndEnabled;
                _dndStart.Text = current.DndStart;
                _dndEnd.Text = current.DndEnd;
                _fullscreen.Checked = current.SuppressFullscreen;

                FillDeviceList();
            }
            finally
            {
                _loading = false;
            }
        }

        private void ApplySettings()
        {
            SettingsData current = AppSettings.Current;
            bool intervalChanged = current.RefreshMinutes != IntervalValue();

            current.StartWithPanel = _startWithPanel.Checked;
            current.HistoryEnabled = _history.Checked;
            current.ThemeMode = ThemeModeValue();
            current.DisplayMode = DisplayModeValue();
            current.IconDevice = IconDeviceValue();
            current.DigitPercent = DigitValue();
            current.IconStyle = IconStyleValue();
            current.IconFont = AppSettings.IconFontKey(_iconFont.SelectedIndex);
            current.AutoColor = _autoColor.Checked;
            current.TrayIconLayout = AppSettings.IconLayoutKey(_iconLayout.SelectedIndex);
            current.ShowVoltage = _showVoltage.Checked;
            current.AllowVoltageEstimate = _allowVoltageEstimate.Checked;
            current.TaskbarWidgetEnabled = _taskbarWidget.Checked;
            current.TaskbarSingleDevice = _taskbarSingle.Checked;
            current.TaskbarBrandColors = _taskbarBrand.Checked;
            current.HideWidgetWhenTaskbarHidden = _taskbarHideOccluded.Checked;
            current.TaskbarOffsetX = (int)_taskbarOffset.Value;
            current.RefreshMinutes = IntervalValue();
            current.PauseWhenIdle = _pauseIdle.Checked;
            current.LowBatteryWarning = _lowWarn.Checked;
            current.WarnLevels = AppSettings.NormalizeWarnLevels(GetWarnLevels());
            current.DndEnabled = _dnd.Checked;
            current.SuppressFullscreen = _fullscreen.Checked;

            string startText;
            string endText;
            if (TryNormalizeDnd(_dndStart.Text, out startText)) { current.DndStart = startText; }
            if (TryNormalizeDnd(_dndEnd.Text, out endText)) { current.DndEnd = endText; }

            string autoStartError;
            if (!AutoStart.SetEnabled(_autoStart.Checked, out autoStartError) &&
                !string.IsNullOrEmpty(autoStartError))
            {
                MessageBox.Show(this, "设置开机自启动失败。\n\n" + autoStartError, "VoltPick",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            // 落盘成功才算「已保存」。写不进去时保留未保存状态并红字说明，
            // 否则用户会以为设置已经生效、关掉设置窗口后实际没写进去。
            string saveError;
            if (AppSettings.TrySave(out saveError))
            {
                MarkClean();
            }
            else
            {
                MarkDirty();
                if (_status != null)
                {
                    _status.Text = "保存失败：" + (string.IsNullOrEmpty(saveError) ? "未知原因" : saveError);
                    _status.ForeColor = Theme.Red;
                }
            }

            NeedsImmediateRefresh = intervalChanged;
            EventHandler handler = Applied;
            if (handler != null)
            {
                try { handler(this, EventArgs.Empty); } catch (Exception) { }
            }
        }

        private void UpdateColorButton()
        {
            if (_colorButton == null)
            {
                return;
            }
            _colorButton.Enabled = !_autoColor.Checked;
            try
            {
                _colorButton.Swatch = _autoColor.Checked
                    ? Color.Empty
                    : Color.FromArgb(AppSettings.Current.CustomColorArgb);
            }
            catch (Exception)
            {
                _colorButton.Swatch = Color.Empty;
            }
        }

        private void PickColor()
        {
            using (ColorDialog dialog = new ColorDialog())
            {
                dialog.FullOpen = true;
                dialog.Color = Color.FromArgb(AppSettings.Current.CustomColorArgb);
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    AppSettings.Current.CustomColorArgb = dialog.Color.ToArgb();
                    UpdateColorButton();
                    UpdateIconPreview();
                    ApplySettings();
                }
            }
        }

        private void UpdateNextRead()
        {
            if (_nextRead == null)
            {
                return;
            }
            int minutes = IntervalValue();
            if (minutes <= 0)
            {
                _nextRead.Text = "只在手动刷新时读取。";
                return;
            }
            // 超过一小时按小时显示，免得出现“每 480 分钟读一次”这种不好读的句子。
            string span = minutes >= 60 && minutes % 60 == 0
                ? (minutes / 60) + " 小时"
                : minutes + " 分钟";
            _nextRead.Text = "每 " + span + "读一次；点托盘图标里的「立即刷新」可以马上读。";
        }

        private void LoadWarnLevels(List<int> levels)
        {
            _warn20.Checked = HasWarnLevel(levels, 20);
            _warn15.Checked = HasWarnLevel(levels, 15);
            _warn10.Checked = HasWarnLevel(levels, 10);
            _warn5.Checked = HasWarnLevel(levels, 5);
        }

        private List<int> GetWarnLevels()
        {
            List<int> levels = new List<int>();
            if (_warn20.Checked) levels.Add(20);
            if (_warn15.Checked) levels.Add(15);
            if (_warn10.Checked) levels.Add(10);
            if (_warn5.Checked) levels.Add(5);
            return levels;
        }

        private static bool HasWarnLevel(List<int> levels, int level)
        {
            return levels != null && levels.Contains(level);
        }
    }
}
