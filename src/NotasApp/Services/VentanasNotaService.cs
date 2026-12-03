namespace NotasApp.Services;

/// <summary>Puente desde Blazor para abrir notas en su ventana flotante (estilo Bloc de notas).</summary>
public class VentanasNotaService
{
    public Task AbrirAsync(Guid id) =>
        System.Windows.Application.Current.Dispatcher.InvokeAsync(() => ((App)System.Windows.Application.Current).AbrirVentanaNota(id)).Task.Unwrap();
}
