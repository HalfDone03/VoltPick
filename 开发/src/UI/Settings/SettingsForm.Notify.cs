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

        private void BuildNotifyPage()
        {
            // 分组挂到本页的内容面板（由 LayoutPages 负责滚动容器尺寸）。
            SettingsSection low = new SettingsSection("低电量提醒");
            _lowWarn = NewCheck("低于阈值时弹通知");
            low.AddRow(_lowWarn);
            _warn20 = NewCheck("20%");
            _warn15 = NewCheck("15%");
            _warn10 = NewCheck("10%");
            _warn5 = NewCheck("5%");
            _warnBoxes = new CheckBox[] { _warn20, _warn15, _warn10, _warn5 };
            for (int i = 0; i < _warnBoxes.Length; i++)
            {
                _warnBoxes[i].CheckedChanged += OnWarnLevelChanged;
            }
            low.AddRow(_warn20, _warn15, _warn10, _warn5);
            low.AddRow(NewNote("勾选需要提醒的档位（至少一个）。同一档位只提醒一次；" +
                "电量回升 5% 或开始充电后重置；单台设备在「设备」页设置的自定义阈值优先。"));
            _notify.Add(low);

            SettingsSection dnd = new SettingsSection("免打扰时段");
            _dnd = NewCheck("这段时间内不弹通知");
            _dndStart = NewText("23:00");
            _dndStart.Width = UiScale.Px(this, 72);
            _dndEnd = NewText("07:00");
            _dndEnd.Width = UiScale.Px(this, 72);
            Panel range = new Panel();
            range.BackColor = Theme.Card;
            // 高度跟着输入框的实际高度走：只给 26 时，字体放大后文本框下沿会被卡片裁掉。
            range.Height = Math.Max(UiScale.Px(this, 26), _dndStart.PreferredHeight);
            range.Width = UiScale.Px(this, 220);
            _dndStart.Location = new Point(0, 0);
            Label to = NewLabel("至", 24);
            to.Location = new Point(UiScale.Px(this, 78), Math.Max(0, (range.Height - to.Height) / 2));
            _dndEnd.Location = new Point(UiScale.Px(this, 104), 0);
            range.Controls.Add(_dndStart);
            range.Controls.Add(to);
            range.Controls.Add(_dndEnd);
            dnd.AddRow(_dnd);
            dnd.AddRow(NewLabel("时段", 96), range);
            _fullscreen = NewCheck("全屏时也不弹提醒");
            dnd.AddRow(_fullscreen);
            dnd.AddRow(NewNote("格式是 24 小时的 时:分，例如 23:00 至 07:00 表示跨夜。"));
            _notify.Add(dnd);

            AddSections(_pageContent[2], _notify);
        }

        /// <summary>四个档位不许全部取消；取消最后一个时把它勾回去，避免落盘成空数组。</summary>
        private void OnWarnLevelChanged(object sender, EventArgs e)
        {
            if (_loading || _warnBoxes == null)
            {
                return;
            }
            bool any = false;
            for (int i = 0; i < _warnBoxes.Length; i++)
            {
                if (_warnBoxes[i].Checked)
                {
                    any = true;
                    break;
                }
            }
            if (any)
            {
                return;
            }
            CheckBox box = sender as CheckBox;
            if (box != null)
            {
                box.Checked = true;
            }
        }
    }
}
