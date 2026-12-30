namespace MayhemAdvisor.Core;

/// <summary>
/// Detecta que una carta de aumento ha cambiado en pantalla (re-roll) aunque el OCR no llegue a leer su nombre nuevo.
///
/// El problema que resuelve: las cartas solo se sustituían cuando se reconocía un nombre nuevo; si el nombre nuevo no
/// se leía (letras vietnamitas, fondo claro, texto translúcido…), la app seguía enseñando el aumento anterior —con sus
/// puntos— y, al hacer clic, apuntaba como elegido ese aumento viejo. Con la huella de los píxeles de la carta se sabe
/// si lo que hay en pantalla sigue siendo lo mismo que cuando se leyó su nombre.
///
/// Es un módulo propio, sin estado compartido ni dependencias: se puede probar sin pantalla ni juego.
/// </summary>
public sealed class CardSlotGuard
{
    public enum Verdict
    {
        /// <summary>Los píxeles son los mismos (o es la primera vez que se mira): la carta sigue siendo la de antes.</summary>
        Keep,
        /// <summary>Los píxeles han cambiado varias lecturas seguidas y el nombre no se lee: el nombre guardado es viejo.</summary>
        Invalidate,
    }

    readonly Dictionary<int, (ulong Signature, int Changes)> _state = [];

    /// <summary>
    /// Cambios de imagen seguidos, con el nombre sin leer, antes de dar la carta por vieja. Con 2 (unas 0,2 s a 10
    /// lecturas por segundo) la animación del re-roll pasa sin quitar cartas que solo estaban borrosas un instante.
    /// </summary>
    public int ChangesToInvalidate { get; init; } = 2;

    /// <summary>Cartas vigiladas ahora mismo (para el registro de diagnóstico).</summary>
    public int Count => _state.Count;

    /// <summary>La carta se ha vuelto a leer con su nombre: lo que hay en pantalla es suyo.</summary>
    public void Confirm(int augmentId, ulong signature) => _state[augmentId] = (signature, 0);

    /// <summary>
    /// La carta no se ha leído en esta vuelta. ¿Sigue siendo la misma o ya es otra? Se compara la huella actual con la
    /// de la última vez que se leyó su nombre; los cambios se acumulan hasta <see cref="ChangesToInvalidate"/>.
    /// </summary>
    public Verdict Check(int augmentId, ulong signature)
    {
        if (!_state.TryGetValue(augmentId, out var state)) { _state[augmentId] = (signature, 0); return Verdict.Keep; }
        if (state.Signature == signature) { _state[augmentId] = (signature, 0); return Verdict.Keep; }

        int changes = state.Changes + 1;
        _state[augmentId] = (state.Signature, changes); // se guarda la firma vieja: el cambio sigue contando
        return changes >= Math.Max(1, ChangesToInvalidate) ? Verdict.Invalidate : Verdict.Keep;
    }

    /// <summary>Se deja de vigilar una carta (ya no está en pantalla).</summary>
    public void Forget(int augmentId) => _state.Remove(augmentId);

    /// <summary>Se olvida todo: nuevas cartas, nueva partida o menos de dos cartas en pantalla.</summary>
    public void Reset() => _state.Clear();
}
