using Microsoft.Win32;

namespace NotasApp.Services;

/// <summary>Tema (oscuro/claro) y tamaño de la interfaz elegidos en Configuración.</summary>
public static class Apariencia
{
    public const int EscalaMinima = 80, EscalaMaxima = 150, EscalaPaso = 10;

    /// <summary>¿Hay que usar el tema claro? "sistema" sigue la configuración de Windows.</summary>
    public static bool EsClaro(Configuracion c) => c.Tema switch
    {
        "claro" => true,
        "sistema" => WindowsEnClaro(),
        _ => false,
    };

    public static int Escala(Configuracion c) => Math.Clamp(c.EscalaFuente, EscalaMinima, EscalaMaxima);

    private static bool WindowsEnClaro()
    {
        try
        {
            using var clave = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return clave?.GetValue("AppsUseLightTheme") is int v && v != 0;
        }
        catch { return false; }
    }
}
