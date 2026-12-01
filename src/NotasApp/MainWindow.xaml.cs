using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Extensions.DependencyInjection;
using NotasApp.Services;

namespace NotasApp;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        var config = App.Servicios.GetRequiredService<ConfiguracionService>().Actual;
        // Evita el destello de color equivocado mientras carga WebView2.
        Environment.SetEnvironmentVariable("WEBVIEW2_DEFAULT_BACKGROUND_COLOR", Apariencia.EsClaro(config) ? "FFF2F2F7" : "FF000000");
        // Caché del navegador interno separada por entorno: si la versión de desarrollo y la
        // instalada comparten carpeta con opciones distintas, WebView2 no arranca.
        Environment.SetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER", System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), $"NotasApp{Entorno.Sufijo}.WebView2"));
        InitializeComponent();
        Title = Entorno.Nombre;
        WebView.Services = App.Servicios;
        SourceInitialized += (_, _) => AplicarApariencia();
        WebView.BlazorWebViewInitialized += (_, e) =>
        {
            // El tamaño lo manda Configuración, no Ctrl+rueda.
            e.WebView.CoreWebView2.Settings.IsZoomControlEnabled = false;
#if !DEBUG
            // Sin atajos de navegador (F5/Ctrl+R recargarían la página, Ctrl+P imprimiría…).
            // En desarrollo se dejan para poder abrir las herramientas con F12.
            e.WebView.CoreWebView2.Settings.AreBrowserAcceleratorKeysEnabled = false;
#endif
            AplicarApariencia();
        };
    }

    /// <summary>Aplica el tamaño de la interfaz y los colores de la ventana según la configuración.</summary>
    public void AplicarApariencia()
    {
        var config = App.Servicios.GetRequiredService<ConfiguracionService>().Actual;
        var claro = Apariencia.EsClaro(config);
        Background = new System.Windows.Media.SolidColorBrush(claro
            ? System.Windows.Media.Color.FromRgb(0xF2, 0xF2, 0xF7) : System.Windows.Media.Colors.Black);
        BarraTitulo(claro);
        if (WebView.WebView?.CoreWebView2 is not null)
        {
            WebView.WebView.ZoomFactor = Apariencia.Escala(config) / 100.0;
            WebView.WebView.DefaultBackgroundColor = claro
                ? System.Drawing.Color.FromArgb(0xF2, 0xF2, 0xF7) : System.Drawing.Color.Black;
        }
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // Cerrar la ventana no cierra la app: queda en la bandeja para los avisos.
        if (!App.Saliendo)
        {
            e.Cancel = true;
            Hide();
            ((App)Application.Current).AvisarSegundoPlano();
        }
        base.OnClosing(e);
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int atributo, ref int valor, int tamano);

    private void BarraTitulo(bool claro)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        int oscuro = claro ? 0 : 1;
        DwmSetWindowAttribute(hwnd, 20, ref oscuro, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
        int color = claro ? 0x00FFFFFF : 0x001E1C1C; // #FFFFFF / #1C1C1E en formato COLORREF (0x00BBGGRR)
        DwmSetWindowAttribute(hwnd, 35, ref color, sizeof(int)); // DWMWA_CAPTION_COLOR
    }
}
