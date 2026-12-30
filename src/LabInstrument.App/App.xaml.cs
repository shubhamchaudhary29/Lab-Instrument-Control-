using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace LabInstrument.App;

public partial class App : Application
{
    private async void Application_Startup(object sender, StartupEventArgs e)
    {
        var viewModel = new MainViewModel();
        var window = new MainWindow { DataContext = viewModel };
        window.Closed += async (_, _) => await viewModel.DisconnectAsync();
        window.Show();

        // Used by the GitHub workflow: --demo-screenshot <path>, with the simulator running.
        if (e.Args.Length == 2 && e.Args[0] == "--demo-screenshot")
        {
            bool succeeded = await RunDemoAsync(viewModel, window, e.Args[1]);
            Shutdown(succeeded ? 0 : 1);
        }
    }

    private async Task<bool> RunDemoAsync(MainViewModel viewModel, MainWindow window, string path)
    {
        try
        {
            await viewModel.ConnectAsync();
            if (viewModel.IsConnected)
            {
                await viewModel.ReadPlateAsync();
            }

            // Wait until data binding and layout have finished.
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            SaveScreenshot((FrameworkElement)window.Content, path);
            if (viewModel.HasError)
            {
                File.WriteAllText(path + ".error.txt", viewModel.Message);
            }

            return !viewModel.HasError;
        }
        catch (Exception ex)
        {
            File.WriteAllText(path + ".error.txt", ex.ToString());
            return false;
        }
    }

    private static void SaveScreenshot(FrameworkElement element, string path)
    {
        var bitmap = new RenderTargetBitmap(
            (int)element.ActualWidth, (int)element.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using FileStream file = File.Create(path);
        encoder.Save(file);
    }
}
