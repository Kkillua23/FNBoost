using System;
using System.Windows.Forms;

namespace FNBoost
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (o, e) => ShowError(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (o, e) => ShowError(e.ExceptionObject as Exception);
            Application.Run(new MainForm());
        }

        private static void ShowError(Exception ex)
        {
            MessageBox.Show(
                "Что-то пошло не так:\n\n" + (ex?.Message ?? "неизвестная ошибка") +
                "\n\nНичего страшного: все изменения можно вернуть кнопкой «Откатить всё».",
                "FN Boost", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
