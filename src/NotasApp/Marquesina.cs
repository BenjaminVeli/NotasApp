using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace NotasApp;

/// <summary>
/// Texto de una línea que, si no cabe, va y vuelve como en Spotify: espera quieto, corre hacia la
/// izquierda hasta mostrar el final, espera y regresa al inicio. Fuente y color se heredan (TextElement.FontSize, TextElement.Foreground, etc.).
/// </summary>
public sealed class Marquesina : Canvas
{
    private const double Velocidad = 18;       // px por segundo
    private static readonly TimeSpan Pausa = TimeSpan.FromSeconds(2.5);

    private readonly TextBlock original = new();
    private readonly StackPanel cinta = new() { Orientation = Orientation.Horizontal };
    private readonly TranslateTransform desplazamiento = new();
    private double anchoTexto = -1, anchoDisponible = -1;

    public Marquesina()
    {
        ClipToBounds = true;
        cinta.RenderTransform = desplazamiento;
        cinta.Children.Add(original);
        Children.Add(cinta);
    }

    public string Texto
    {
        get => original.Text;
        set
        {
            // Una sola línea: los saltos que a veces vienen en los metadatos se vuelven espacios.
            var limpio = string.Join(' ', (value ?? "").Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries));
            if (limpio == original.Text) return;
            original.Text = limpio;
            anchoTexto = -1; // fuerza a recalcular en el próximo acomodo
            InvalidateMeasure();
        }
    }

    /// <summary>Vuelve al inicio y espera antes de moverse (al abrir la tarjeta, por ejemplo).</summary>
    public void Reiniciar()
    {
        anchoTexto = -1;
        InvalidateArrange();
    }

    protected override Size MeasureOverride(Size constraint)
    {
        base.MeasureOverride(constraint); // Canvas mide a los hijos sin límite: da el ancho real del texto
        return new Size(0, cinta.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size tamano)
    {
        base.ArrangeOverride(tamano);
        Ajustar(tamano.Width);
        return tamano;
    }

    private void Ajustar(double disponible)
    {
        var ancho = original.DesiredSize.Width;
        if (ancho == anchoTexto && disponible == anchoDisponible) return;
        anchoTexto = ancho;
        anchoDisponible = disponible;

        desplazamiento.BeginAnimation(TranslateTransform.XProperty, null);
        desplazamiento.X = 0;

        if (ancho <= disponible || disponible <= 0)
        {
            OpacityMask = null;
            return;
        }

        // Bordes que se desvanecen para que el texto entre y salga suave.
        var borde = Math.Min(14 / disponible, 0.15);
        OpacityMask = new LinearGradientBrush(
            new GradientStopCollection
            {
                new(Colors.Transparent, 0),
                new(Colors.Black, borde * 0.5),
                new(Colors.Black, 1 - borde),
                new(Colors.Transparent, 1),
            },
            new Point(0, 0), new Point(1, 0));

        // Va y vuelve: espera, corre hasta que se ve el final, espera y regresa al inicio.
        var recorrido = ancho - disponible + 4; // un poco más para que el final no quede bajo el desvanecido
        var viaje = TimeSpan.FromSeconds(Math.Max(recorrido / Velocidad, 1.2));
        var suave = new SineEase { EasingMode = EasingMode.EaseInOut };
        var animacion = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
        animacion.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        animacion.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(Pausa)));
        animacion.KeyFrames.Add(new EasingDoubleKeyFrame(-recorrido, KeyTime.FromTimeSpan(Pausa + viaje), suave));
        animacion.KeyFrames.Add(new DiscreteDoubleKeyFrame(-recorrido, KeyTime.FromTimeSpan(Pausa + viaje + Pausa)));
        animacion.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(Pausa + viaje + Pausa + viaje), suave));
        desplazamiento.BeginAnimation(TranslateTransform.XProperty, animacion);
    }
}
