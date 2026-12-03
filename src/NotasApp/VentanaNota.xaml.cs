using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using NotasApp.Data;
using NotasApp.Services;

namespace NotasApp;

/// <summary>
/// Ventana flotante de una nota, al estilo del Bloc de notas: solo el texto, editable y con
/// autoguardado. Ocupa poco, puede quedar siempre visible y recuerda su posición y tamaño.
/// </summary>
public partial class VentanaNota : Window
{
    private const double FuenteMinima = 9, FuenteMaxima = 32;

    public Guid ItemId { get; }

    private readonly ItemService items = App.Servicios.GetRequiredService<ItemService>();
    private readonly ConfiguracionService config = App.Servicios.GetRequiredService<ConfiguracionService>();
    private readonly DispatcherTimer guardar;
    private bool sucio, cargando;
    private string ultimoGuardado = "";

    public VentanaNota(Item item)
    {
        InitializeComponent();
        ItemId = item.Id;
        guardar = new DispatcherTimer(TimeSpan.FromMilliseconds(700), DispatcherPriority.Background, async (_, _) => await GuardarAsync(), Dispatcher);
        guardar.Stop();

        Mostrar(item);
        RestaurarPosicion();
        AplicarFuente(config.Actual.FuenteVentanaNota);
        AplicarColores();
        SourceInitialized += (_, _) => AplicarColores();
        Activated += async (_, _) => await RecargarSiNoHayCambiosAsync();
        items.Cambio += AlCambiarItems;
        Estado.Text = "Guardado";
    }

    private void Mostrar(Item item)
    {
        cargando = true;
        Title = string.IsNullOrWhiteSpace(item.Titulo) ? "Nota" : item.Titulo;
        if (Texto.Text != item.Contenido)
        {
            var cursor = Texto.CaretIndex;
            Texto.Text = item.Contenido;
            Texto.CaretIndex = Math.Min(cursor, Texto.Text.Length);
        }
        ultimoGuardado = item.Contenido;
        cargando = false;
        AlMoverCursor(this, new RoutedEventArgs());
    }

    // ---------- Guardado ----------

    private void AlCambiarTexto(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (cargando) return;
        sucio = Texto.Text != ultimoGuardado;
        Estado.Text = sucio ? "Editando…" : "Guardado";
        guardar.Stop();
        if (sucio) guardar.Start();
    }

    private async Task GuardarAsync()
    {
        guardar.Stop();
        if (!sucio) return;
        var contenido = Texto.Text;
        try
        {
            await items.ActualizarContenidoAsync(ItemId, contenido);
            ultimoGuardado = contenido;
            sucio = Texto.Text != contenido;
            Estado.Text = sucio ? "Editando…" : "Guardado";
            if (sucio) guardar.Start();
        }
        catch (Exception ex)
        {
            Estado.Text = "No se pudo guardar";
            Estado.ToolTip = ex.Message;
        }
    }

    /// <summary>Si la nota cambió en la app (o en otra ventana) y aquí no hay cambios sin guardar, la refresca.</summary>
    private void AlCambiarItems() => Dispatcher.BeginInvoke(async () => await RecargarSiNoHayCambiosAsync());

    private async Task RecargarSiNoHayCambiosAsync()
    {
        if (sucio) return;
        var item = await items.ObtenerAsync(ItemId);
        if (item is null) { Close(); return; } // la eliminaron
        if (!sucio) Mostrar(item);
    }

    // ---------- Barra de estado y teclado ----------

    private void AlMoverCursor(object sender, RoutedEventArgs e)
    {
        var indice = Texto.CaretIndex;
        var linea = Texto.GetLineIndexFromCharacterIndex(indice);
        if (linea < 0)
        {
            // Antes del primer layout: se cuenta a mano.
            var antes = Texto.Text[..Math.Min(indice, Texto.Text.Length)];
            linea = antes.Count(c => c == '\n');
            Posicion.Text = $"Ln {linea + 1}, Col {antes.Length - antes.LastIndexOf('\n')}";
            return;
        }
        var col = indice - Texto.GetCharacterIndexFromLineIndex(linea) + 1;
        Posicion.Text = $"Ln {linea + 1}, Col {col}";
    }

    private void AlRueda(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        e.Handled = true;
        CambiarFuente(e.Delta > 0 ? 1 : -1);
    }

    private void AlTecla(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.OemPlus or Key.Add: CambiarFuente(1); e.Handled = true; break;
                case Key.OemMinus or Key.Subtract: CambiarFuente(-1); e.Handled = true; break;
                case Key.D0 or Key.NumPad0: AplicarFuente(14, guardarConfig: true); e.Handled = true; break;
                case Key.S: _ = GuardarAsync(); e.Handled = true; break;
                case Key.T: Fijar.IsChecked = !Fijar.IsChecked; e.Handled = true; break;
                case Key.W: Close(); e.Handled = true; break;
            }
        }
    }

    private void CambiarFuente(int paso) => AplicarFuente(Texto.FontSize + paso, guardarConfig: true);

    private void AplicarFuente(double tamano, bool guardarConfig = false)
    {
        tamano = Math.Clamp(tamano, FuenteMinima, FuenteMaxima);
        Texto.FontSize = tamano;
        Zoom.Text = $"{Math.Round(tamano / 14 * 100)}%";
        if (guardarConfig) config.Guardar(c => c.FuenteVentanaNota = tamano);
    }

    private void AlFijar(object sender, RoutedEventArgs e) => Topmost = Fijar.IsChecked == true;

    // ---------- Posición y apariencia ----------

    private void RestaurarPosicion()
    {
        if (!config.Actual.VentanasNota.TryGetValue(ItemId, out var g))
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            return;
        }
        // Solo si sigue cayendo dentro de la pantalla (p. ej. se desconectó un monitor).
        var visible = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        if (g.Ancho >= MinWidth && g.Alto >= MinHeight && visible.IntersectsWith(new Rect(g.Izquierda, g.Arriba, g.Ancho, g.Alto)))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            (Left, Top, Width, Height) = (g.Izquierda, g.Arriba, g.Ancho, g.Alto);
        }
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Fijar.IsChecked = g.SiempreVisible;
    }

    private void GuardarPosicion()
    {
        var r = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        config.Guardar(c => c.VentanasNota[ItemId] = new VentanaNotaGuardada
        {
            Izquierda = r.Left, Arriba = r.Top, Ancho = r.Width, Alto = r.Height, SiempreVisible = Topmost,
        });
    }

    public void AplicarColores()
    {
        var claro = Apariencia.EsClaro(config.Actual);
        Brush Color(uint argb) => new SolidColorBrush(System.Windows.Media.Color.FromArgb(
            (byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));

        Background = claro ? Color(0xFFFFFFFF) : Color(0xFF1C1C1E);
        Texto.Foreground = claro ? Color(0xFF1C1C1E) : Color(0xFFF5F5F7);
        Texto.CaretBrush = Texto.Foreground;
        Texto.SelectionBrush = Color(0xFF0A84FF);
        Barra.Background = claro ? Color(0xFFF2F2F7) : Color(0xFF141414);
        var secundario = claro ? Color(0xFF6E6E73) : Color(0xFF8E8E93);
        Posicion.Foreground = Zoom.Foreground = Estado.Foreground = Fijar.Foreground = secundario;

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        int oscuro = claro ? 0 : 1;
        DwmSetWindowAttribute(hwnd, 20, ref oscuro, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
        int caption = claro ? 0x00FFFFFF : 0x001E1C1C;
        DwmSetWindowAttribute(hwnd, 35, ref caption, sizeof(int)); // DWMWA_CAPTION_COLOR
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        guardar.Stop();
        if (sucio)
        {
            // Se espera en otro hilo: al salir de la app no hay tiempo para un guardado en segundo plano.
            var contenido = Texto.Text;
            try { Task.Run(() => items.ActualizarContenidoAsync(ItemId, contenido)).Wait(TimeSpan.FromSeconds(5)); }
            catch { /* el texto sigue en la base con la última versión guardada */ }
            sucio = false;
        }
        GuardarPosicion();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        items.Cambio -= AlCambiarItems;
        base.OnClosed(e);
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int atributo, ref int valor, int tamano);
}
