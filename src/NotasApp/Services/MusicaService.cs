using Windows.Media.Control;
using Windows.Storage.Streams;
using Sesion = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Gestor = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;

namespace NotasApp.Services;

/// <summary>Lo que está sonando en Spotify. Posición y duración vienen de Windows; la posición se interpola.</summary>
public sealed record Cancion(
    string Titulo,
    string Artista,
    byte[]? Portada,
    bool Reproduciendo,
    TimeSpan Posicion,
    TimeSpan Duracion,
    DateTimeOffset PosicionTomada,
    bool PuedeAdelantar)
{
    /// <summary>Posición estimada ahora (Spotify solo informa la posición de vez en cuando).</summary>
    public TimeSpan PosicionActual
    {
        get
        {
            var pos = Reproduciendo ? Posicion + (DateTimeOffset.Now - PosicionTomada) : Posicion;
            if (pos < TimeSpan.Zero) return TimeSpan.Zero;
            return Duracion > TimeSpan.Zero && pos > Duracion ? Duracion : pos;
        }
    }
}

/// <summary>
/// Sigue la sesión de Spotify en los controles multimedia de Windows (los mismos del panel de
/// volumen): título, artista, portada, progreso, y permite pausar o cambiar de canción.
/// Funciona con Spotify de escritorio y el de Microsoft Store.
/// </summary>
public sealed class MusicaService(ConfiguracionService config) : IDisposable
{
    private Gestor? gestor;
    private Sesion? sesion;
    private readonly SemaphoreSlim leyendo = new(1, 1);

    /// <summary>Null si Spotify no está abierto o no tiene nada cargado.</summary>
    public Cancion? Actual { get; private set; }

    /// <summary>La isla musical está activada en Configuración.</summary>
    public bool Activa => config.Actual.IslaMusical;

    /// <summary>Se dispara (en cualquier hilo) cuando cambia la canción, el estado o la configuración.</summary>
    public event Action? Cambio;

    public async void Iniciar()
    {
        try
        {
            gestor = await Gestor.RequestAsync();
            gestor.SessionsChanged += (_, _) => BuscarSesion();
            BuscarSesion();
        }
        catch (Exception)
        {
            // Sin controles multimedia (Windows muy recortado): la isla simplemente no aparece.
        }
    }

    public void Activar(bool activa)
    {
        config.Guardar(c => c.IslaMusical = activa);
        Cambio?.Invoke();
    }

    public async Task AlternarAsync()
    {
        if (sesion is { } s) await s.TryTogglePlayPauseAsync();
    }

    public async Task SiguienteAsync()
    {
        if (sesion is { } s) await s.TrySkipNextAsync();
    }

    public async Task AnteriorAsync()
    {
        if (sesion is { } s) await s.TrySkipPreviousAsync();
    }

    /// <summary>Salta a una parte de la canción. Muestra la posición nueva enseguida, sin esperar a Spotify.</summary>
    public async Task IrAAsync(TimeSpan posicion)
    {
        if (sesion is not { } s || Actual is not { } c) return;
        var inicio = s.GetTimelineProperties()?.StartTime ?? TimeSpan.Zero;
        if (await s.TryChangePlaybackPositionAsync((inicio + posicion).Ticks))
            Publicar(c with { Posicion = posicion, PosicionTomada = DateTimeOffset.Now });
    }

    private static bool EsSpotify(Sesion s) =>
        s.SourceAppUserModelId?.Contains("spotify", StringComparison.OrdinalIgnoreCase) == true;

    private void BuscarSesion()
    {
        var nueva = gestor?.GetSessions().FirstOrDefault(EsSpotify);
        if (ReferenceEquals(nueva, sesion)) return;

        if (sesion is not null)
        {
            sesion.MediaPropertiesChanged -= AlCambiarSesion;
            sesion.PlaybackInfoChanged -= AlCambiarSesion;
            sesion.TimelinePropertiesChanged -= AlCambiarSesion;
        }
        sesion = nueva;
        if (sesion is not null)
        {
            sesion.MediaPropertiesChanged += AlCambiarSesion;
            sesion.PlaybackInfoChanged += AlCambiarSesion;
            sesion.TimelinePropertiesChanged += AlCambiarSesion;
        }
        _ = LeerAsync();
    }

    private void AlCambiarSesion(Sesion s, object _) => _ = LeerAsync();

    private async Task LeerAsync()
    {
        await leyendo.WaitAsync();
        try
        {
            var s = sesion;
            if (s is null)
            {
                Publicar(null);
                return;
            }

            var props = await s.TryGetMediaPropertiesAsync();
            if (props is null || string.IsNullOrWhiteSpace(props.Title))
            {
                Publicar(null);
                return;
            }

            var info = s.GetPlaybackInfo();
            var reproduciendo = info?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var puedeAdelantar = info?.Controls?.IsPlaybackPositionEnabled == true;
            var linea = s.GetTimelineProperties();
            var duracion = linea is null ? TimeSpan.Zero : linea.EndTime - linea.StartTime;
            var posicion = linea?.Position ?? TimeSpan.Zero;
            var tomada = linea?.LastUpdatedTime ?? DateTimeOffset.Now;
            // Algunas versiones informan una fecha vieja o futura: se acota para no saltar.
            if (tomada > DateTimeOffset.Now || DateTimeOffset.Now - tomada > TimeSpan.FromHours(1))
                tomada = DateTimeOffset.Now;

            // La portada solo se vuelve a leer cuando cambia la canción.
            var misma = Actual is { } a && a.Titulo == props.Title && a.Artista == props.Artist;
            var portada = misma ? Actual!.Portada : await LeerPortadaAsync(props.Thumbnail);

            Publicar(new Cancion(props.Title, props.Artist ?? "", portada, reproduciendo, posicion, duracion, tomada, puedeAdelantar));
        }
        catch (Exception)
        {
            // Spotify se cerró a mitad de la lectura: se espera al próximo evento.
        }
        finally
        {
            leyendo.Release();
        }
    }

    private static async Task<byte[]?> LeerPortadaAsync(IRandomAccessStreamReference? referencia)
    {
        if (referencia is null) return null;
        try
        {
            using var flujo = await referencia.OpenReadAsync();
            if (flujo.Size == 0) return null;
            using var lector = new DataReader(flujo);
            await lector.LoadAsync((uint)flujo.Size);
            var bytes = new byte[flujo.Size];
            lector.ReadBytes(bytes);
            return bytes;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void Publicar(Cancion? cancion)
    {
        Actual = cancion;
        Cambio?.Invoke();
    }

    public void Dispose() => leyendo.Dispose();
}
