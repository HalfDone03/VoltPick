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

        /// <summary>
        /// 把三个下拉框的当前取值喂给预览：样式、字体、数字大小任一变化都立刻重画，
        /// 不用先点保存再回托盘确认。
        /// </summary>
        private void UpdateIconPreview()
        {
            if (_iconPreview == null)
            {
                return;
            }

            _iconPreview.SetState(IconStyleValue(), AppSettings.IconFontKey(_iconFont.SelectedIndex),
                DigitValue(), false, AppSettings.IconLayoutKey(_iconLayout.SelectedIndex),
                IconPreviewCategory(), _autoColor.Checked, AppSettings.Current.CustomColorArgb);
        }

        /// <summary>
        /// 预览里画哪一类设备图形：跟「图标设备」下拉走，选「自动选择」时用鼠标做示例。
        /// </summary>
        private DeviceCategory IconPreviewCategory()
        {
            if (_iconDevice == null)
            {
                return DeviceCategory.Mouse;
            }
            switch (_iconDevice.SelectedIndex)
            {
                case 1: return DeviceCategory.Mouse;
                case 2: return DeviceCategory.Keyboard;
                case 3: return DeviceCategory.Headset;
                case 4: return DeviceCategory.Gamepad;
                default: return DeviceCategory.Mouse;
            }
        }

        private void BuildDisplayPage()
        {
            // 分组挂到本页的内容面板（由 LayoutPages 负责滚动容器尺寸）。
            SettingsSection tray = new SettingsSection("托盘图标");
            _displayMode = NewCombo(new string[] { "所有设备合计", "只显示最低电量", "单台设备" });
            _iconDevice = NewCombo(new string[] { "自动选择", "鼠标", "键盘", "耳机", "手柄" });
            _digitSize = NewCombo(new string[] { "不显示数字（留点）", "较小", "标准", "较大" });
            _iconStyle = NewCombo(new string[] { "柔和（细窄）", "经典（高大）", "圆润（扁矮）" });
            _iconFont = NewCombo(AppSettings.IconFontLabels);
            _iconLayout = NewCombo(AppSettings.IconLayoutLabels);
            _iconPreview = new IconStylePreview();
            _iconStyle.SelectedIndexChanged += delegate { UpdateIconPreview(); };
            _digitSize.SelectedIndexChanged += delegate { UpdateIconPreview(); };
            _iconFont.SelectedIndexChanged += delegate { UpdateIconPreview(); };
            _iconLayout.SelectedIndexChanged += delegate { UpdateIconPreview(); };
            _autoColor = NewCheck("按电量自动配色");
            _autoColor.CheckedChanged += delegate { UpdateColorButton(); UpdateIconPreview(); };
            _iconDevice.SelectedIndexChanged += delegate { UpdateIconPreview(); };
            _colorButton = NewButton("选择颜色…", false);
            _colorButton.Click += delegate { PickColor(); };
            tray.AddRow(NewLabel("显示内容", 96), _displayMode);
            tray.AddRow(NewLabel("图标设备", 96), _iconDevice);
            tray.AddRow(NewLabel("显示样式", 96), _iconLayout);
            tray.AddRow(NewLabel("数字大小", 96), _digitSize);
            tray.AddRow(NewLabel("图标样式", 96), _iconStyle);
            tray.AddRow(NewLabel("数字字体", 96), _iconFont);
            tray.AddRow(NewLabel("效果预览", 96), _iconPreview);
            tray.AddRow(_autoColor);
            tray.AddRow(NewLabel("固定颜色", 96), _colorButton);
            _display.Add(tray);

            SettingsSection panel = new SettingsSection("设备面板");
            _showVoltage = NewCheck("在设备卡片里显示电压");
            _allowVoltageEstimate = NewCheck("按电压估算电量（仅 ZOWIE 等只报电压的设备）");
            panel.AddRow(_showVoltage);
            panel.AddRow(_allowVoltageEstimate);
            _display.Add(panel);

            SettingsSection widget = new SettingsSection("任务栏");
            _taskbarWidget = NewCheck("在任务栏时钟旁显示电量（失败自动回退托盘）");
            _taskbarSingle = NewCheck("一次只显示一个设备（悬停滚轮切换）");
            _taskbarBrand = NewCheck("使用品牌色（罗技蓝、雷蛇绿等）");
            _taskbarHideOccluded = NewCheck("任务栏被遮挡时隐藏挂件（打游戏不挡画面）");
            _taskbarOffset = new NumericUpDown();
            _taskbarOffset.Minimum = -300;
            _taskbarOffset.Maximum = 300;
            _taskbarOffset.Value = 0;
            _taskbarOffset.BackColor = Theme.Input;
            _taskbarOffset.ForeColor = Theme.Text;
            widget.AddRow(_taskbarWidget);
            widget.AddRow(_taskbarSingle);
            widget.AddRow(_taskbarBrand);
            widget.AddRow(_taskbarHideOccluded);
            widget.AddRow(NewLabel("距通知区偏移(px)", 120), _taskbarOffset);
            _display.Add(widget);

            UpdateIconPreview();
            AddSections(_pageContent[1], _display);
        }
    }
}
