using System;

namespace AIUsageTracker.Services
{
    public class AppServices : IDisposable
    {
        public AppSettingsStore SettingsStore { get; private set; }
        public AppSettings Settings { get; private set; }
        public StorageService Storage { get; private set; }
        public ForegroundContextService ForegroundContext { get; private set; }
        public SurfaceClassifier Classifier { get; private set; }
        public AIQualificationService Qualification { get; private set; }
        public PythonBridgeService PythonBridge { get; private set; }
        public TrackerCoordinator Coordinator { get; private set; }
        public ExportService Export { get; private set; }

        public AppServices()
        {
            SettingsStore = new AppSettingsStore();
            Settings = SettingsStore.Settings;
            Storage = new StorageService();
            ForegroundContext = new ForegroundContextService();
            Classifier = new SurfaceClassifier(Settings);
            Qualification = new AIQualificationService(Settings);
            PythonBridge = new PythonBridgeService(Settings);
            Coordinator = new TrackerCoordinator(Settings, ForegroundContext, PythonBridge, Classifier, Qualification, Storage);
            Export = new ExportService(Storage);
        }

        public void Dispose()
        {
            PythonBridge.Dispose();
        }
    }
}
