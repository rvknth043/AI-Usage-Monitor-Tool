using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using AIUsageTracker.Services;
using AIUsageTracker.ViewModels;
using Serilog;

namespace AIUsageTracker
{
    public partial class App : Application
    {
        private AppServices _services;

        protected override async void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            Directory.CreateDirectory(AppPaths.DataFolder);
            Directory.CreateDirectory(Path.Combine(AppPaths.DataFolder, "logs"));
            Log.Logger = new LoggerConfiguration()
                .MinimumLevel.Information()
                .WriteTo.File(Path.Combine(AppPaths.DataFolder, "logs", "ai-usage-tracker-.log"), rollingInterval: RollingInterval.Day)
                .CreateLogger();

            DispatcherUnhandledException += (sender, args) =>
            {
                Log.Error(args.Exception, "Unhandled dispatcher exception");
                args.Handled = true;
                MessageBox.Show(args.Exception.Message, "AI Usage Tracker", MessageBoxButton.OK, MessageBoxImage.Error);
            };
            TaskScheduler.UnobservedTaskException += (sender, args) =>
            {
                Log.Error(args.Exception, "Unobserved task exception");
                args.SetObserved();
            };

            _services = new AppServices();
            await _services.Storage.InitializeAsync();

            var mainWindow = new MainWindow();
            var viewModel = new MainViewModel(_services);
            mainWindow.DataContext = viewModel;
            mainWindow.Width = _services.Settings.WindowWidth;
            mainWindow.Height = _services.Settings.WindowHeight;
            MainWindow = mainWindow;
            mainWindow.Show();

            if (_services.Settings.StartMinimized)
            {
                mainWindow.WindowState = WindowState.Minimized;
            }

            await viewModel.StartAsync();
        }

        protected override async void OnExit(ExitEventArgs e)
        {
            if (_services != null)
            {
                await _services.Coordinator.StopAsync();
                _services.Dispose();
            }

            Log.CloseAndFlush();
            base.OnExit(e);
        }
    }
}
