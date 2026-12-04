using System.Windows.Controls;
using System.Windows.Threading;

namespace SekiroCoopHub.Presentation.Views;

public partial class HomeView : UserControl
{
    public HomeView()
    {
        InitializeComponent();
        Loaded += (_, _) => Dispatcher.BeginInvoke(
            new Action(() => PageScroll.ScrollToTop()),
            DispatcherPriority.ContextIdle);
    }
}
