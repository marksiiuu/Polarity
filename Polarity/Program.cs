namespace Polarity
{
    internal static class Program
    {
        /// <summary>
        ///  The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main()
        {
            // To customize application configuration such as set high DPI settings or default font,
            // see https://aka.ms/applicationconfiguration.
            ApplicationConfiguration.Initialize();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (_, e) =>
            {
                Polarity.Ui.Dialogs.Error(Form.ActiveForm, "An unexpected application error occurred.", e.Exception);
            };
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            {
                if (e.ExceptionObject is Exception ex)
                    Polarity.Ui.Dialogs.Error(null, "A fatal error occurred.", ex);
            };
            TaskScheduler.UnobservedTaskException += (_, e) =>
            {
                e.SetObserved();
            };
            Application.Run(new LoginForm());
        }
    }
}