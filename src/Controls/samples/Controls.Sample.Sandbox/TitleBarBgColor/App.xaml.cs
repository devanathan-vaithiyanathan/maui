namespace TitleBarBgColor
{
    public partial class App : Application
    {
        private readonly AppShellViewModel appShellViewModel;

        public App(AppShellViewModel appShellViewModel)
        {
            this.appShellViewModel = appShellViewModel;
            InitializeComponent();
        }

        protected override Window CreateWindow(IActivationState? activationState)
        {
            return new Window(new AppShell(appShellViewModel));
        }
    }
}
