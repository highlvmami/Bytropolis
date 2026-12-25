using System.Diagnostics;
using Bytropolis.Core;
using Bytropolis.Shared;
using System.Windows.Forms;

namespace Bytropolis.Launcher;

/// <summary>Kaldırma sorusu (W9): ayar ve geçmiş kalsın mı? Yalnız uygulamanın kendi klasörlerine dokunur.</summary>
internal static class Uninstall
{
    private static readonly string[] Ours = ["settings.json", "settings.json.bozuk", "bytropolis.db", "bytropolis.db-wal", "bytropolis.db-shm"];
    private static readonly string[] OurFolders = ["logs", "cache", "webview", "guard"];

    public static int Run(Install install, string data)
    {
        var t = Texts.Current;
        t.Use("system");
        if (!install.Exists) return 1;
        Application.EnableVisualStyles();
        using var form = new Form
        {
            Text = t["uninstall.title"], AutoScaleMode = AutoScaleMode.Dpi, AutoScaleDimensions = new(96, 96), Font = System.Drawing.SystemFonts.MessageBoxFont,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, StartPosition = FormStartPosition.CenterScreen,
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath),
        };
        var rows = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Padding = new(20), WrapContents = false };
        var wipe = new CheckBox { Text = t["uninstall.wipe"], AutoSize = true, MaximumSize = new(440, 0), Margin = new(3, 8, 3, 14) };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Anchor = AnchorStyles.Right };
        buttons.Controls.Add(new Button { Text = t["common.cancel"], AutoSize = true, DialogResult = DialogResult.Cancel });
        buttons.Controls.Add(new Button { Text = t["uninstall.go"], AutoSize = true, DialogResult = DialogResult.OK });
        rows.Controls.Add(new Label { Text = t["uninstall.text"], AutoSize = true, MaximumSize = new(440, 0) });
        rows.Controls.Add(wipe);
        rows.Controls.Add(buttons);
        form.Controls.Add(rows);
        form.CancelButton = (Button)buttons.Controls[0];
        form.ActiveControl = buttons.Controls[0];
        if (form.ShowDialog() != DialogResult.OK) return 1;

        var running = install.Running();
        if (running.Count > 0)
        {
            foreach (var p in running) { p.CloseMainWindow(); p.WaitForExit(15_000); }
            if (install.Running().Count > 0) { MessageBox.Show(t["uninstall.running"], t["uninstall.title"], MessageBoxButtons.OK, MessageBoxIcon.Information); return 1; }
        }
        Integration.RemoveAll(install.Root);
        if (wipe.Checked) Wipe(data);
        // Bu program da silinecek klasörün içinde; işi Velopack'in kendi aracı bitirir.
        Process.Start(new ProcessStartInfo(install.Update, "--silent uninstall") { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() })!.Dispose();
        return 0;
    }

    /// <summary>Yalnız uygulamanın yazdığı adları siler; klasörde başka bir şey varsa klasör kalır.</summary>
    internal static void Wipe(string data)
    {
        if (!Directory.Exists(data)) return;
        foreach (var f in Ours) File.Delete(Path.Combine(data, f));
        foreach (var d in OurFolders)
        {
            var path = Path.Combine(data, d);
            if (Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0) Directory.Delete(path, recursive: true);
        }
        if (!Directory.EnumerateFileSystemEntries(data).Any()) Directory.Delete(data);
    }
}
