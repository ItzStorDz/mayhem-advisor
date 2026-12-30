using System.Globalization;
using System.Numerics;
using System.Text;

namespace MayhemAdvisor.Core;

/// <summary>
/// Texto de las cartas de aumento en vietnamita tal y como lo lee el OCR de Windows.
///
/// Windows no trae motor de OCR vietnamita, así que las cartas se leen con el motor de otro idioma (español, inglés…)
/// y el texto llega de dos maneras: sin las marcas de tono (ọ, ử, ằ, ẫ…) o con letras cambiadas por otras parecidas
/// (đ → d/P, ơ → o, 0 → o, 1 → l…). Comparar eso con el nombre del catálogo letra a letra rechazaba nombres
/// perfectamente legibles: «Ngọn Lửa Song Sinh» o «Đến Giờ Đồ Sát» no se reconocían nunca.
///
/// Aquí las dos partes (lo leído y el nombre del catálogo) se llevan a la misma forma canónica y se comparan
/// admitiendo los errores que el OCR comete de verdad, con un tope para no aceptar cualquier cosa.
/// Es un módulo propio, sin dependencias y sin estado: se puede probar sin abrir el juego ni capturar la pantalla.
/// </summary>
public static class VietnameseText
{
    /// <summary>
    /// Forma canónica para comparar: minúsculas, sin marcas de tono, «đ/Đ» → «d», solo letras y números.
    /// «Đến Giờ Đồ Sát» y «den gio do sat» dan lo mismo; también «ĐÊN GIỜ ĐỒ SÁT» o «Đến  Giờ  Đồ Sát».
    /// </summary>
    public static string Fold(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        // 1) FormC primero: una «o» seguida del punto de abajo (U+0323) se compone en «ọ» y luego se quita entera.
        //    Sin esto, el punto se quedaría como marca suelta y la letra siguiente se comía el hueco.
        var composed = s.Normalize(NormalizationForm.FormC);
        var mapped = new StringBuilder(composed.Length);
        foreach (var c in composed)
            mapped.Append(c switch
            {
                'đ' or 'Đ' => 'd', // el vietnamita tiene su propia letra: NFD no la descompone en «d»
                'ð' or 'Ð' => 'd', // lo que devuelve el OCR cuando no conoce «đ»
                // Lo que el lector en español lee con otras letras (turco, 1.9.8): la «ı» sin punto como «i» y los signos
                // que sustituyen a «ş/g/ı» por «s/i».
                'ı' or 'İ' => 'i',
                '•' or '·' or '∙' => 'i',
                '$' => 's',
                _ => c,
            });

        // 2) Descomponer y quedarse con la letra base: «ử» = «u» + marcas → «u»; «ă» = «a» + breve → «a».
        var decomposed = mapped.ToString().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark) continue;
            if (!char.IsLetterOrDigit(c)) continue; // espacios, guiones, «¡», comas: no cuentan
            sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }

    /// <summary>
    /// Coste de convertir <paramref name="a"/> en <paramref name="b"/>: 0 si son iguales, 0,4 por una letra que el OCR
    /// confunde con otra (0/o, 1/l, 5/s, 8/b…), 1 por una letra distinta, 1 por una de más o de menos y 1 por dos
    /// letras cambiadas de sitio. Es la distancia de Levenshtein con esos pesos.
    /// </summary>
    public static double EditCost(string a, string b)
    {
        if (a == b) return 0;
        int n = a.Length, m = b.Length;
        if (n == 0) return m;
        if (m == 0) return n;

        // Sin reservar memoria en el montículo: esto se llama decenas de miles de veces por lectura de pantalla. Los
        // nombres de aumento no pasan de ~40 letras, así que las tres filas de la tabla caben en la pila.
        Span<double> twoBack = m < 48 ? stackalloc double[m + 1] : new double[m + 1];
        Span<double> prev = m < 48 ? stackalloc double[m + 1] : new double[m + 1];
        Span<double> cur = m < 48 ? stackalloc double[m + 1] : new double[m + 1];
        for (int j = 0; j <= m; j++) prev[j] = j;

        for (int i = 1; i <= n; i++)
        {
            cur[0] = i;
            for (int j = 1; j <= m; j++)
            {
                double best = prev[j - 1] + SubCost(a[i - 1], b[j - 1]);
                double del = prev[j] + 1;
                if (del < best) best = del;
                double ins = cur[j - 1] + 1;
                if (ins < best) best = ins;
                // Dos letras cambiadas de sitio («gion» por «gio n», «pors» por «pros») son un solo error.
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    double swap = twoBack[j - 2] + 1;
                    if (swap < best) best = swap;
                }
                cur[j] = best;
            }
            var recycle = twoBack; twoBack = prev; prev = cur; cur = recycle;
        }
        return prev[m];
    }

    /// <summary>Parecido entre 0 y 1 (1 = igual), a partir del coste y del largo del nombre más largo.</summary>
    public static double Similarity(string a, string b) => 1.0 - EditCost(a, b) / Math.Max(1, Math.Max(a.Length, b.Length));

    /// <summary>
    /// ¿Se puede dar por leído el nombre del catálogo <paramref name="name"/> con lo que ha leído el OCR?
    /// Hacen falta dos cosas a la vez: el parecido mínimo de su largo (un nombre corto aguanta menos errores) y un tope
    /// de errores absoluto (para que un nombre largo no acabe valiendo cualquier cosa).
    /// </summary>
    public static bool Accept(string ocr, string name, out double similarity)
    {
        // El largo mínimo lo decide AugmentMatcher.MinLength (4 letras; 2 en chino y coreano, donde cada carácter vale más).
        if (ocr.Length < 2 || name.Length < 2) { similarity = 0; return false; }
        if (ocr == name) { similarity = 1; return true; }

        // Descarte barato antes de la tabla: si al nombre del catálogo le faltan más letras de las que puede añadir el
        // OCR, no hace falta calcular la distancia. Quita ~90 % de las comparaciones (2 operaciones por nombre).
        ulong got = LetterMask(ocr), want = LetterMask(name);
        if (got != 0 && want != 0 && BitOperations.PopCount(got & ~want) > (name.Length <= 9 ? 1 : name.Length <= 13 ? 2 : 3))
        {
            similarity = 0;
            return false;
        }

        double cost = EditCost(ocr, name);
        int longest = Math.Max(ocr.Length, name.Length);
        similarity = 1.0 - cost / longest;
        return cost <= MaxCost(name.Length) && similarity >= Threshold(name.Length);
    }

    /// <summary>Parecido mínimo según el largo del nombre del catálogo.</summary>
    public static double Threshold(int nameLength) => nameLength switch
    {
        <= 5 => 0.90,
        <= 9 => 0.84,
        <= 13 => 0.80,
        _ => 0.77,
    };

    /// <summary>Errores máximos (con los pesos de <see cref="EditCost"/>) según el largo del nombre del catálogo.</summary>
    public static double MaxCost(int nameLength) => nameLength switch
    {
        <= 5 => 0.9,
        <= 9 => 1.6,
        <= 13 => 2.2,
        _ => 2.8,
    };

    /// <summary>Letras distintas que tiene el texto: un bit por letra o dígito (a-z, 0-9). Se usa para descartar rápido.</summary>
    static ulong LetterMask(string s)
    {
        ulong mask = 0;
        foreach (var c in s)
        {
            int bit = c is >= '0' and <= '9' ? c - '0' : c is >= 'a' and <= 'z' ? c - 'a' + 10 : -1;
            if (bit >= 0) mask |= 1UL << bit;
        }
        return mask;
    }

    static double SubCost(char a, char b) => a == b ? 0 : Confused(a, b) ? 0.4 : 1.0;

    /// <summary>
    /// Parejas de caracteres que el OCR confunde cuando lee latín con un motor que no es del idioma: los dígitos que
    /// se parecen a letras (0/o, 1/l, 5/s, 8/b, 9/g) y letras de trazo parecido.
    /// </summary>
    public static bool Confused(char x, char y)
    {
        if (x == y) return false;
        if (x > y) (x, y) = (y, x);
        return (x, y) switch
        {
            ('0', 'o') or ('1', 'i') or ('1', 'l') or ('2', 'z') or ('3', 'e') or ('5', 's')
            or ('6', 'b') or ('6', 'g') or ('8', 'b') or ('9', 'g') or ('i', 'j')
            or ('b', 'h') or ('d', 'o') or ('g', 'q') or ('l', 't') or ('m', 'n') or ('n', 'r') or ('u', 'v')
                => true,
            _ => false,
        };
    }
}
