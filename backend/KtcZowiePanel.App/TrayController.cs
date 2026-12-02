using KtcZowiePanel.Core.Models;

namespace KtcZowiePanel.App;

internal sealed class TrayController : IDisposable
{
    private readonly NotifyIcon icon;
    private readonly Icon smallIcon;
    private readonly ContextMenuStrip menu = new();
    private readonly Font boldFont;

    public TrayController(Icon artwork, ProfileStore store, MainForm window)
    {
        menu.Renderer = new ToolStripProfessionalRenderer(new TrayColors()) { RoundedEdges = true };
        menu.ForeColor = Color.FromArgb(28, 30, 35);
        menu.BackColor = Color.FromArgb(250, 251, 253);
        boldFont = new Font(menu.Font, FontStyle.Bold);
        var open = menu.Items.Add("打开面板", null, (_, _) => window.ShowPanel());
        open.Font = boldFont;
        menu.Items.Add(new ToolStripSeparator());
        var slots = new ToolStripMenuItem[3];
        for (int i = 0; i < slots.Length; i++)
        {
            string slot = $"gamer{i + 1}";
            var item = new ToolStripMenuItem();
            item.Click += async (_, _) =>
            {
                var p = store.Profiles.FirstOrDefault(p => p.Slot == slot);
                if (p != null) await RunAsync(() => window.ApplyProfileAsync(p.Id, true));
            };
            menu.Items.Add(item);
            slots[i] = item;
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("立即从 OSD 同步", null, async (_, _) => await RunAsync(window.SyncNowAsync));
        var auto = menu.Items.Add("", null, (_, _) =>
        {
            try { window.SetPreferences(store.Preferences with { AutoGameModeEnabled = !store.Preferences.AutoGameModeEnabled }); }
            catch (Exception ex) { Report(ex.Message); }
        });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出", null, (_, _) => window.RequestExit());
        menu.Opening += (_, _) =>
        {
            for (int i = 0; i < slots.Length; i++)
            {
                var profile = store.Profiles.FirstOrDefault(p => p.Slot == $"gamer{i + 1}");
                slots[i].Text = $"Gamer {i + 1} · {profile?.Name.Replace("&", "&&") ?? "未绑定"}";
                slots[i].Enabled = profile != null;
                slots[i].Checked = profile != null && profile.Id == store.ActiveProfileId && !window.PreviewActive;
            }
            auto.Text = store.Preferences.AutoGameModeEnabled ? "暂停 Auto Game Mode" : "恢复 Auto Game Mode";
        };
        smallIcon = new Icon(artwork, SystemInformation.SmallIconSize);
        icon = new NotifyIcon { Icon = smallIcon, Text = "Z-DECK · KTC 25M1 (400Hz)", ContextMenuStrip = menu, Visible = true };
        icon.MouseDoubleClick += (_, e) => { if (e.Button == MouseButtons.Left) window.ShowPanel(); };
    }

    public void UpdateIdentity(MonitorIdentity identity)
    {
        icon.Text = !identity.Connected || !identity.IsKtc25M1 ? "Z-DECK · KTC 25M1 · 未连接" : identity.RefreshRateHz > 0
            ? $"Z-DECK · KTC 25M1 ({identity.RefreshRateHz:0}Hz)" : "Z-DECK · KTC 25M1";
    }

    private async Task RunAsync(Func<Task> action)
    {
        try { await action(); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Report(ex.Message); }
    }

    public void Report(string message) => icon.ShowBalloonTip(3000, "Z-DECK · KTC 25M1", message, ToolTipIcon.Warning);

    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
        smallIcon.Dispose();
        menu.Dispose();
        boldFont.Dispose();
    }

    private sealed class TrayColors : ProfessionalColorTable
    {
        private static readonly Color Surface = Color.FromArgb(250, 251, 253);
        public override Color ToolStripDropDownBackground => Surface;
        public override Color ImageMarginGradientBegin => Surface;
        public override Color ImageMarginGradientMiddle => Surface;
        public override Color ImageMarginGradientEnd => Surface;
        public override Color MenuItemSelected => Color.FromArgb(230, 241, 255);
        public override Color MenuItemBorder => Color.FromArgb(165, 205, 255);
        public override Color MenuBorder => Color.FromArgb(214, 220, 230);
        public override Color SeparatorDark => Color.FromArgb(228, 232, 238);
        public override Color SeparatorLight => Surface;
        public override Color CheckBackground => Color.FromArgb(225, 238, 255);
        public override Color CheckSelectedBackground => Color.FromArgb(208, 229, 255);
    }
}
