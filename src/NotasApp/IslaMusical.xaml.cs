using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using NotasApp.Services;

namespace NotasApp;

/// <summary>
/// "Isla dinámica" de Spotify y YouTube: una píldora negra arriba al centro de la pantalla, siempre encima,
/// que se agranda al pasar el mouse para mostrar progreso y controles. No roba el foco, no aparece
/// en la barra de tareas ni en Alt+Tab, y se esconde con apps en pantalla completa.
/// </summary>
public partial class IslaMusical : Window
{
    private const double AnchoChico = 196, AltoChico = 34, AnchoGrande = 360, AltoGrande = 150;
    private const string IconoPlay = "", IconoPausa = "";

    private readonly MusicaService musica;
    private readonly DispatcherTimer reloj;
    private readonly DispatcherTimer contraer;
    private readonly List<Rectangle> barras = [];
    private bool ecualizadorAndando;
    private byte[]? portadaMostrada;

    public IslaMusical(MusicaService musica)
    {
        InitializeComponent();
        this.musica = musica;

        CrearBarras(EcualizadorChico, 3, 12);
        CrearBarras(EcualizadorGrande, 4, 16);

        reloj = new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, (_, _) => Actualizar(), Dispatcher);
        contraer = new DispatcherTimer(TimeSpan.FromMilliseconds(350), DispatcherPriority.Normal, (_, _) =>
        {
            contraer!.Stop();
            if (!arrastrando) Expandir(false);
        }, Dispatcher);
        contraer.Stop();

        SourceInitialized += (_, _) => EstiloFlotante();
        musica.Cambio += AlCambiarMusica;
        SystemEvents.DisplaySettingsChanged += AlCambiarPantalla;
        Actualizar();
    }

    private void AlCambiarMusica() => Dispatcher.BeginInvoke(Actualizar);
    private void AlCambiarPantalla(object? s, EventArgs e) => Dispatcher.BeginInvoke(Posicionar);

    /// <summary>Muestra, oculta y refresca la isla según lo que suena y si hay pantalla completa.</summary>
    private void Actualizar()
    {
        var c = musica.Actual;
        var seguir = musica.Activa && c is not null;
        if (seguir) reloj.Start(); else reloj.Stop();

        if (!seguir || PantallaCompleta())
        {
            if (IsVisible)
            {
                Hide();
                Expandir(false, animar: false);
            }
            Ecualizador(false);
            return;
        }

        TituloChico.Text = c!.Titulo;
        Titulo.Texto = c.Titulo;
        Artista.Texto = c.Artista;
        if (!ReferenceEquals(c.Portada, portadaMostrada))
        {
            portadaMostrada = c.Portada;
            var imagen = CrearImagen(c.Portada);
            PortadaChica.Source = imagen;
            PortadaGrande.Source = imagen;
            PincelFondo.ImageSource = imagen is null ? null : Difuminar(imagen);
        }
        BotonReproducir.Content = c.Reproduciendo ? IconoPausa : IconoPlay;
        BotonReproducir.ToolTip = c.Reproduciendo ? "Pausar" : "Reproducir";
        Ecualizador(c.Reproduciendo);

        Total.Text = c.Duracion > TimeSpan.Zero ? Tiempo(c.Duracion) : "";
        ZonaProgreso.Cursor = c.PuedeAdelantar ? System.Windows.Input.Cursors.Hand : null;
        if (!arrastrando)
        {
            var pos = c.PosicionActual;
            Transcurrido.Text = Tiempo(pos);
            MostrarProgreso(c.Duracion > TimeSpan.Zero ? Math.Clamp(pos / c.Duracion, 0, 1) : 0);
        }

        if (!IsVisible)
        {
            Posicionar();
            Show();
        }
    }

    private void Posicionar()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Top;
    }

    // ---------- Expandir / contraer ----------

    private void AlEntrar(object sender, System.Windows.Input.MouseEventArgs e)
    {
        contraer.Stop();
        // Al abrir, los textos largos arrancan desde el inicio con su pausa.
        if (objetivo == 0)
        {
            Titulo.Reiniciar();
            Artista.Reiniciar();
        }
        Expandir(true);
    }

    private void AlSalir(object sender, System.Windows.Input.MouseEventArgs e) => contraer.Start();

    // Animación con resorte (como en iOS): "avance" va de 0 (píldora) a 1 (tarjeta) y de él salen
    // tamaño, esquinas y opacidades en cada cuadro. Si se interrumpe a mitad, sigue desde donde
    // está con su velocidad, sin saltos.
    private double avance, velocidad, objetivo;
    private bool animando;
    private TimeSpan ultimoCuadro;

    private void Expandir(bool expandir, bool animar = true)
    {
        objetivo = expandir ? 1 : 0;
        if (!animar)
        {
            avance = objetivo;
            velocidad = 0;
            Aplicar();
            DetenerResorte();
            return;
        }
        if (animando) return;
        animando = true;
        ultimoCuadro = TimeSpan.Zero;
        CompositionTarget.Rendering += AlCuadro;
    }

    private void AlCuadro(object? sender, EventArgs e)
    {
        var ahora = ((RenderingEventArgs)e).RenderingTime;
        if (ahora == ultimoCuadro) return; // WPF a veces repite el mismo cuadro
        var dt = ultimoCuadro == TimeSpan.Zero ? 1 / 60.0 : Math.Min((ahora - ultimoCuadro).TotalSeconds, 0.05);
        ultimoCuadro = ahora;

        // Al abrir rebota apenas; al cerrar se asienta sin rebote.
        const double rigidez = 320;
        var amortiguacion = 2 * Math.Sqrt(rigidez) * (objetivo > 0 ? 0.78 : 1.0);
        // Pasos chicos para que la física sea estable con cualquier frecuencia de pantalla.
        for (var t = 0.0; t < dt; t += 1 / 240.0)
        {
            var paso = Math.Min(1 / 240.0, dt - t);
            var aceleracion = rigidez * (objetivo - avance) - amortiguacion * velocidad;
            velocidad += aceleracion * paso;
            avance += velocidad * paso;
        }

        if (Math.Abs(objetivo - avance) < 0.001 && Math.Abs(velocidad) < 0.01)
        {
            avance = objetivo;
            velocidad = 0;
            DetenerResorte();
        }
        Aplicar();
    }

    private void DetenerResorte()
    {
        if (!animando) return;
        animando = false;
        CompositionTarget.Rendering -= AlCuadro;
    }

    private void Aplicar()
    {
        var p = avance; // puede pasar un poco de 1 por el rebote
        var ancho = AnchoChico + (AnchoGrande - AnchoChico) * p;
        var alto = AltoChico + (AltoGrande - AltoChico) * p;
        Isla.Width = ancho;
        Isla.Height = alto;
        var radio = Math.Min(17 + 11 * Math.Clamp(p, 0, 1), alto / 2);
        Isla.CornerRadius = new CornerRadius(radio);
        // El fondo va dentro del borde de 1 px: su radio es 1 menos para calzar justo.
        FondoPortada.CornerRadius = VeloFondo.CornerRadius = new CornerRadius(Math.Max(radio - 1, 0));

        var c = Math.Clamp(p, 0, 1);
        FondoPortada.Opacity = Math.Clamp((c - 0.15) / 0.6, 0, 1);
        Compacto.Opacity = Math.Clamp(1 - c / 0.3, 0, 1);
        var e = Math.Clamp((c - 0.35) / 0.55, 0, 1);
        Expandido.Opacity = e * e * (3 - 2 * e); // suavizado
        Expandido.Visibility = c > 0.02 ? Visibility.Visible : Visibility.Collapsed;
        EscalaExpandido.ScaleX = EscalaExpandido.ScaleY = 0.94 + 0.06 * c;
    }

    // ---------- Controles ----------

    private async void AlAlternar(object sender, RoutedEventArgs e) => await Intentar(musica.AlternarAsync);
    private async void AlSiguiente(object sender, RoutedEventArgs e) => await Intentar(musica.SiguienteAsync);
    private async void AlAnterior(object sender, RoutedEventArgs e) => await Intentar(musica.AnteriorAsync);

    private static async Task Intentar(Func<Task> accion)
    {
        try { await accion(); }
        catch (Exception) { } // Spotify se cerró justo: el próximo evento oculta la isla.
    }

    // ---------- Adelantar (clic o arrastre en la barra) ----------

    private bool arrastrando;
    private double fraccionArrastre;

    private void MostrarProgreso(double fraccion)
    {
        Progreso.ScaleX = fraccion;
        PosicionPerilla.X = fraccion * ZonaProgreso.ActualWidth - Perilla.Width / 2;
    }

    private double FraccionEn(System.Windows.Input.MouseEventArgs e) =>
        ZonaProgreso.ActualWidth > 0 ? Math.Clamp(e.GetPosition(ZonaProgreso).X / ZonaProgreso.ActualWidth, 0, 1) : 0;

    private void Previsualizar(double fraccion)
    {
        fraccionArrastre = fraccion;
        MostrarProgreso(fraccion);
        if (musica.Actual is { Duracion: var d } && d > TimeSpan.Zero) Transcurrido.Text = Tiempo(d * fraccion);
    }

    private void AlPresionarProgreso(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (musica.Actual is not { Duracion: var d } || d <= TimeSpan.Zero) return;
        arrastrando = true;
        ZonaProgreso.CaptureMouse();
        Resaltar(true);
        Previsualizar(FraccionEn(e));
        e.Handled = true;
    }

    private void AlArrastrarProgreso(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (arrastrando) Previsualizar(FraccionEn(e));
    }

    private async void AlSoltarProgreso(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (!arrastrando) return;
        Previsualizar(FraccionEn(e));
        var fraccion = fraccionArrastre;
        ZonaProgreso.ReleaseMouseCapture(); // dispara AlPerderCaptura
        if (musica.Actual is { Duracion: var d } && d > TimeSpan.Zero)
            await Intentar(() => musica.IrAAsync(d * fraccion));
        Actualizar();
    }

    private void AlPerderCaptura(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!arrastrando) return;
        arrastrando = false;
        if (!ZonaProgreso.IsMouseOver) Resaltar(false);
        if (!Isla.IsMouseOver) contraer.Start();
    }

    private void AlEntrarProgreso(object sender, System.Windows.Input.MouseEventArgs e) => Resaltar(true);

    private void AlSalirProgreso(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!arrastrando) Resaltar(false);
    }

    /// <summary>Al pasar el mouse la barra engorda un poco y aparece la perilla.</summary>
    private void Resaltar(bool si)
    {
        BarraProgreso.Height = si ? 6 : 4;
        Perilla.Opacity = si ? 1 : 0;
    }

    // ---------- Ecualizador ----------

    private void CrearBarras(Panel panel, int cantidad, double alto)
    {
        for (var i = 0; i < cantidad; i++)
        {
            var barra = new Rectangle
            {
                Style = (Style)FindResource("Barra"),
                Height = alto,
                RenderTransform = new ScaleTransform(1, 0.3),
            };
            panel.Children.Add(barra);
            barras.Add(barra);
        }
    }

    private void Ecualizador(bool andando)
    {
        if (ecualizadorAndando == andando) return;
        ecualizadorAndando = andando;
        // Duraciones distintas por barra para que no se muevan al unísono.
        double[] tiempos = [0.42, 0.55, 0.36, 0.48];
        for (var i = 0; i < barras.Count; i++)
        {
            var escala = (ScaleTransform)barras[i].RenderTransform;
            if (andando)
            {
                var animacion = new DoubleAnimation(0.25, 1, TimeSpan.FromSeconds(tiempos[i % tiempos.Length]))
                {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
                    BeginTime = TimeSpan.FromMilliseconds(i * 90),
                };
                escala.BeginAnimation(ScaleTransform.ScaleYProperty, animacion);
            }
            else
            {
                escala.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                escala.ScaleY = 0.3;
            }
        }
    }

    // ---------- Utilidades ----------

    private static BitmapImage? CrearImagen(byte[]? bytes)
    {
        if (bytes is null) return null;
        try
        {
            var imagen = new BitmapImage();
            imagen.BeginInit();
            imagen.CacheOption = BitmapCacheOption.OnLoad;
            imagen.DecodePixelWidth = 128;
            imagen.StreamSource = new MemoryStream(bytes);
            imagen.EndInit();
            imagen.Freeze();
            return imagen;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Versión muy difuminada de la portada para el fondo. Se dibuja una vez por canción en una
    /// imagen chica (el desenfoque en vivo sobre una ventana transparente haría tirones), y al
    /// estirarla al tamaño de la tarjeta queda suave. Se dibuja más grande que el recorte para que
    /// los bordes no se oscurezcan.
    /// </summary>
    private static BitmapSource? Difuminar(BitmapSource origen)
    {
        try
        {
            const int ancho = 180, alto = 75, sobra = 24;
            var imagen = new Image
            {
                Source = origen,
                Stretch = Stretch.UniformToFill,
                Margin = new Thickness(-sobra),
                Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 22, KernelType = System.Windows.Media.Effects.KernelType.Gaussian },
            };
            var marco = new Grid { Width = ancho, Height = alto, ClipToBounds = true, Children = { imagen } };
            marco.Measure(new Size(ancho, alto));
            marco.Arrange(new Rect(0, 0, ancho, alto));
            marco.UpdateLayout();
            var resultado = new RenderTargetBitmap(ancho, alto, 96, 96, PixelFormats.Pbgra32);
            resultado.Render(marco);
            resultado.Freeze();
            return resultado;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string Tiempo(TimeSpan t) =>
        t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : $"{(int)t.TotalMinutes}:{t.Seconds:D2}";

    /// <summary>Hay un juego, un video o una presentación en pantalla completa.</summary>
    private static bool PantallaCompleta()
    {
        // QUNS_BUSY = 2, QUNS_RUNNING_D3D_FULL_SCREEN = 3, QUNS_PRESENTATION_MODE = 4
        return SHQueryUserNotificationState(out var estado) == 0 && estado is 2 or 3 or 4;
    }

    /// <summary>Sin foco al hacer clic y fuera de Alt+Tab.</summary>
    private void EstiloFlotante()
    {
        const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        var hwnd = new WindowInteropHelper(this).Handle;
        SetWindowLong(hwnd, GWL_EXSTYLE, GetWindowLong(hwnd, GWL_EXSTYLE) | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
    }

    protected override void OnClosed(EventArgs e)
    {
        musica.Cambio -= AlCambiarMusica;
        SystemEvents.DisplaySettingsChanged -= AlCambiarPantalla;
        reloj.Stop();
        contraer.Stop();
        DetenerResorte();
        base.OnClosed(e);
    }

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int estado);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int indice);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hwnd, int indice, int valor);
}
