using Markdig;

namespace NotasApp.Services;

/// <summary>Convierte el contenido de notas y reuniones (markdown simple) a HTML para mostrarlo.</summary>
public static class MarkdownTexto
{
    // Un solo salto de línea ya se muestra como línea nueva (como en el textarea de origen),
    // y se desactiva HTML crudo para no ejecutar nada que el usuario haya escrito o pegado.
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseSoftlineBreakAsHardlineBreak()
        .DisableHtml()
        .Build();

    public static string ARenderizar(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? "" : Markdown.ToHtml(texto, Pipeline);
}
