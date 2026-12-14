using StardewModManager.App.Forms;

namespace StardewModManager.App;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            MessageBox.Show(
                $"Đã xảy ra lỗi ngoài ý muốn:\n\n{e.Exception.Message}",
                "Lỗi ứng dụng — Stardew Valley Mod Manager",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        };

        try
        {
            Application.Run(new MainForm());
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Không thể khởi động ứng dụng:\n\n{ex.Message}",
                "Lỗi khởi động — Stardew Valley Mod Manager",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }
}
