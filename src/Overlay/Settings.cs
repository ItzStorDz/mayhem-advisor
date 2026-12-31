using System.Text.Json;
using MayhemAdvisor.Core;

namespace MayhemAdvisor.Overlay;

/// <summary>Ajustes del usuario (pestaña Ajustes de la ventana principal y menú de la bandeja), en settings.json.</summary>
public sealed class Settings
{
    /// <summary>Pulsar "Aceptar" solo cuando sale "¡Partida encontrada!".</summary>
    public bool AutoAccept { get; set; }
    /// <summary>Con AutoAccept: solo en colas de ARAM: Caos (las demás se dejan para que las aceptes tú).</summary>
    public bool AutoAcceptOnlyMayhem { get; set; } = true;
    /// <summary>
    /// Idioma de la app y del panel: "es", "en", "pt", "fr", "de", "vi" o "ko" (ver Lang.All). La primera vez, el de Windows si es
    /// uno de esos; si no, inglés.
    /// </summary>
    public string Language { get; set; } = Lang.Normalize(System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
    /// <summary>Al salir las cartas, el panel salta solo a la pestaña "Aumentos".</summary>
    public bool AutoAugmentsTab { get; set; } = true;
    /// <summary>Opciones de administrador (p. ej. la carpeta de datos con el registro): solo en el PC del creador.</summary>
    public bool Admin { get; set; }
    /// <summary>Mostrar el panel lateral en la partida.</summary>
    public bool ShowPanel { get; set; } = true;
    /// <summary>Ventana aparte con la build en vivo (para un segundo monitor), aunque ShowPanel esté quitado.</summary>
    public bool MonitorWindow { get; set; }
    /// <summary>El panel y la ventana principal, sin la tarjeta gráfica (en algunas parpadean o salen en negro).</summary>
    public bool NoGpu { get; set; }
    /// <summary>En la selección de campeón, escribir la build de la app en la tienda del juego (item set).</summary>
    public bool ShopItemSet { get; set; } = true;
    /// <summary>Enviar partidas y errores anónimos para mejorar la app (ver Cloud.cs y PRIVACY.md). Se puede quitar.</summary>
    public bool ShareData { get; set; } = true;
    /// <summary>Ya se enseñó el aviso de los datos anónimos (hasta entonces no se envía nada).</summary>
    public bool DataNoticeShown { get; set; }
    /// <summary>Ya se avisó de que falta el lector de Windows del idioma del juego (ruso…): una sola vez.</summary>
    public bool OcrLanguageTipShown { get; set; }
    /// <summary>Día (aaaa-mm-dd) en que salió «¿Qué te parece la app?» al acabar una partida: como mucho una vez al día.</summary>
    public string? FeedbackAskedOn { get; set; }
    /// <summary>Ya envió su opinión o una sugerencia: no se le vuelve a preguntar (le queda la pestaña «Sugerencias»).</summary>
    public bool FeedbackSent { get; set; }
    /// <summary>Pulsó «No volver a preguntar» en la ventana de después de la partida.</summary>
    public bool FeedbackNeverAsk { get; set; }

    static string FilePath => Path.Combine(Paths.DataDir, "settings.json");
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Settings Load()
    {
        try { return File.Exists(FilePath) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new() : new(); }
        catch (Exception ex) when (ex is IOException or JsonException) { Log.Write($"No pude leer los ajustes: {ex.Message}"); return new(); }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Paths.DataDir);
            // Primero a un archivo aparte y luego se cambia de nombre: un apagón a medias ya no deja los ajustes rotos (se
            // perdían todos, idioma y «no volver a preguntar» incluidos).
            File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(this, Json));
            File.Move(FilePath + ".tmp", FilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write($"No pude guardar los ajustes: {ex.Message}"); }
    }
}
