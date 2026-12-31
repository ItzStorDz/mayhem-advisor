using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using MayhemAdvisor.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace MayhemAdvisor.Overlay;

/// <summary>
/// Ventana principal: la interfaz es HTML/CSS (carpeta wwwroot) dibujada con WebView2,
/// el motor de Edge que ya trae Windows. Al cerrarla se libera toda su memoria; el overlay sigue funcionando.
/// </summary>
public sealed class DashboardWindow : Window
{
    static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    static WebView2 NewWeb() => new() { DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 11, 15, 20) };
    WebView2 _web = NewWeb();
    // Las ventanas abiertas a la vez (esta y «¿Qué te parece la app?») comparten navegador interno: tienen que pedirlo igual.
    static int _open;
    static bool _openNoGpu;
    readonly Func<JsonElement, Task<object?>> _onMessage;
    readonly string? _startPage;
    readonly string _file;
    bool _ready;
    bool _broken; // el navegador interno se cayó: la ventana ya no sirve (ver InitAsync)
    // Para las imágenes que aún no están en el PC (ver IconCache).
    static readonly HttpClient IconHttp = new() { Timeout = TimeSpan.FromSeconds(10) };

    /// <param name="onMessage">Responde a lo que pide la página (devuelve el mensaje de respuesta o null).</param>
    /// <param name="startPage">Pestaña con la que se abre (p. ej. "acerca"); null = la primera.</param>
    /// <param name="file">La página de wwwroot (la ventanita de sugerencias usa sugerencias.html).</param>
    public DashboardWindow(Func<JsonElement, Task<object?>> onMessage, string? startPage = null, string file = "index.html")
    {
        _onMessage = onMessage;
        _startPage = startPage;
        _file = file;
        Title = "Mayhem Advisor";
        Icon = AppIcon.ForWindow();
        Width = 1120;
        Height = 740;
        MinWidth = 860;
        MinHeight = 560;
        Background = new SolidColorBrush(Color.FromRgb(11, 15, 20));
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Content = _web;
        SourceInitialized += (_, _) => UseDarkTitleBar();
        Loaded += async (_, _) => await InitAsync();
        Closed += (_, _) => { _open--; _closed = true; DisposeWeb(); };
    }

    bool _closed;
    void DisposeWeb() { try { _web.Dispose(); } catch (Exception ex) when (ex is InvalidOperationException or COMException) { } }

    /// <summary>Ajustes → «Sin aceleración gráfica» (se aplica al abrir la ventana).</summary>
    public bool NoGpu { get; init; }

    async Task InitAsync()
    {
        CoreWebView2Environment env;
        if (_open++ == 0) _openNoGpu = NoGpu;
        try
        {
            // Si el navegador interno de antes aún se está cerrando (o se abrió con otras opciones), Windows contesta «en uso»:
            // la ventana se quedaba en blanco. Se espera un poco y se prueba otra vez con uno nuevo.
            for (int attempt = 1; ; attempt++)
                try
                {
                    env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Paths.DataDir, "webview2"),
                        _openNoGpu ? new CoreWebView2EnvironmentOptions("--disable-gpu") : null);
                    await _web.EnsureCoreWebView2Async(env);
                    break;
                }
                catch (Exception ex) when (ex is COMException or InvalidOperationException && !_closed)
                {
                    if (attempt == 1 || attempt == 12) Log.Write($"La ventana principal no se pudo abrir (intento {attempt}): {ex.Message}");
                    if (attempt == 12) { Close(); return; } // se puede volver a abrir desde la bandeja
                    await Task.Delay(700);
                    if (_closed) return;
                    DisposeWeb();
                    Content = _web = NewWeb();
                }
        }
        catch (WebView2RuntimeNotFoundException)
        {
            System.Windows.MessageBox.Show(Lang.L("Falta el componente WebView2 de Microsoft Edge. Instálalo desde la web de Microsoft y vuelve a abrir.",
                "Microsoft Edge WebView2 is missing. Install it from Microsoft's website and open the app again."), "Mayhem Advisor");
            Close();
            return;
        }

        var core = _web.CoreWebView2;
        // Si el navegador interno se cae (pasa en algunos PCs: informes del 13-14 y del 22-24 de noviembre), esta ventana ya no
        // sirve. Antes la app le seguía mandando datos en cada vuelta y apuntaba un error cada vez («The WebView control is no
        // longer valid», 38 seguidos en un PC). Ahora se cierra (se puede volver a abrir desde la bandeja, con un navegador
        // nuevo); si solo se cae la página, se recarga.
        core.ProcessFailed += (_, e) =>
        {
            Log.Write($"La ventana principal falló ({e.ProcessFailedKind}, {e.Reason})");
            if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) Broken();
            else if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)
            {
                _ready = false; // la página vuelve a decir «ready» al cargar
                try { core.Reload(); } catch (Exception ex) when (ex is InvalidOperationException or COMException) { Broken(); }
            }
        };
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.SetVirtualHostNameToFolderMapping("mayhem.local", Path.Combine(AppContext.BaseDirectory, "wwwroot"), CoreWebView2HostResourceAccessKind.Allow);
        // Las imágenes del juego salen del PC (IconCache): la página las pide a CommunityDragon como siempre y aquí se le da
        // el archivo guardado; si no está, se baja y se guarda. Si tampoco se puede, la pide la página por su cuenta.
        foreach (var origin in new[] { "https://raw.communitydragon.org", GameData.IconOrigin }.Distinct())
            core.AddWebResourceRequestedFilter(origin + "/*", CoreWebView2WebResourceContext.Image);
        core.WebResourceRequested += async (_, e) =>
        {
            var deferral = e.GetDeferral();
            try
            {
                if (await IconCache.GetAsync(e.Request.Uri, IconHttp) is { } file)
                    e.Response = env.CreateWebResourceResponse(new MemoryStream(await File.ReadAllBytesAsync(file)), 200, "OK",
                        $"Content-Type: {IconCache.Mime(file)}\nCache-Control: max-age=86400");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or COMException) { }
            finally { deferral.Complete(); }
        };
        core.WebMessageReceived += async (_, e) =>
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            if (doc.RootElement.TryGetProperty("type", out var t) && t.GetString() == "ready") _ready = true;
            if (await _onMessage(doc.RootElement) is { } reply) Push(reply);
        };
        core.Navigate($"https://mayhem.local/{_file}" + (_startPage is null ? "" : "#" + _startPage));
        // MAYHEM_TEST_CAPTURE: solo para las pruebas (pulsa «Copiar imagen» del resumen de partida al cargar).
        if (Environment.GetEnvironmentVariable("MAYHEM_TEST_CAPTURE") is not null)
            core.NavigationCompleted += async (_, _) =>
            {
                await Task.Delay(6000);
                var state = await core.ExecuteScriptAsync("(document.querySelector('#gamesBody')?.innerText ?? '').slice(0, 160)");
                Log.Write($"Prueba de captura: {state}");
                await core.ExecuteScriptAsync("document.querySelector('[data-capture=copy]')?.click()");
            };
    }

    // Barra de título oscura a juego con la página (si no, Windows la pinta con el color de acento, p. ej. rojo).
    // DWMWA_USE_IMMERSIVE_DARK_MODE = 20; en Windows 11 también el color del título y del borde (34, 35, 36).
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    void UseDarkTitleBar()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        int on = 1, caption = 0x00140F0B /* #0b0f14 en formato 0x00BBGGRR */, border = 0x00304A5C, text = 0x00D8E4EC;
        DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int));
        DwmSetWindowAttribute(hwnd, 35, ref caption, sizeof(int));
        DwmSetWindowAttribute(hwnd, 34, ref border, sizeof(int));
        DwmSetWindowAttribute(hwnd, 36, ref text, sizeof(int));
    }

    /// <summary>
    /// Guarda como imagen un trozo de la página (la tarjeta de la partida): x, y, ancho y alto en píxeles CSS. Se guarda en
    /// Imágenes\Mayhem Advisor y, si <paramref name="copy"/>, también se copia al portapapeles para pegarlo en Discord o WhatsApp.
    /// Devuelve la ruta del archivo (o null si falló).
    /// </summary>
    /// <param name="viewWidth">Ancho de la página en píxeles CSS (window.innerWidth): con él sale la escala de la captura.</param>
    public async Task<string?> CaptureAsync(double x, double y, double w, double h, double viewWidth, string name, bool copy)
    {
        if (_broken) return null;
        try
        {
            if (_web.CoreWebView2 is null) return null;
            using var ms = new MemoryStream();
            await _web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, ms);
            ms.Position = 0;
            using var full = new System.Drawing.Bitmap(ms);
            // La captura sale en píxeles reales: la escala de Windows (125 %, 150 %…) multiplica las medidas CSS.
            double scale = full.Width / Math.Max(1.0, viewWidth > 0 ? viewWidth : _web.ActualWidth);
            var rect = System.Drawing.Rectangle.Intersect(new System.Drawing.Rectangle(0, 0, full.Width, full.Height),
                new System.Drawing.Rectangle((int)Math.Round(x * scale), (int)Math.Round(y * scale), (int)Math.Round(w * scale), (int)Math.Round(h * scale)));
            if (rect.Width < 10 || rect.Height < 10) return null;
            using var part = full.Clone(rect, full.PixelFormat);
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Mayhem Advisor");
            Directory.CreateDirectory(dir);
            var safe = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            var file = Path.Combine(dir, $"{safe} {DateTime.Now:yyyy-MM-dd HH-mm-ss}.png");
            part.Save(file, System.Drawing.Imaging.ImageFormat.Png);
            Log.Write($"Imagen de la partida guardada: {file} ({rect.Width}x{rect.Height})");
            if (copy)
            {
                using var png = new MemoryStream();
                part.Save(png, System.Drawing.Imaging.ImageFormat.Png);
                png.Position = 0;
                var image = System.Windows.Media.Imaging.BitmapFrame.Create(png, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                System.Windows.Clipboard.SetImage(image);
            }
            return file;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or System.Runtime.InteropServices.ExternalException or InvalidOperationException)
        {
            Log.Write($"No pude guardar la imagen de la partida: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    /// <summary>Envía datos a la página (si ya cargó). Si el navegador interno ya no responde, se cierra la ventana.</summary>
    public void Push(object message)
    {
        if (!_ready || _broken) return;
        try
        {
            _web.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(message, Json));
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException)
        {
            Log.Write($"La ventana principal ya no responde ({ex.GetType().Name}): se cierra");
            Broken();
        }
    }

    /// <summary>El navegador interno se cayó: no se le manda nada más y se cierra la ventana (la app sigue).</summary>
    void Broken()
    {
        if (_broken) return;
        _broken = true;
        _ready = false;
        Dispatcher.InvokeAsync(() => { try { Close(); } catch (InvalidOperationException) { } });
    }
}
