# La ventana aparte del proceso $ProcessId (user32), en JSON. $Action: ver | mover x y ancho alto | cerrar.
# probar.js pone las dos variables delante y lo pasa como comando.
Add-Type @'
using System; using System.Text; using System.Runtime.InteropServices;
public static class W {
  public delegate bool P(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(P p, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int t, bool r);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  public struct R { public int L, T, Ri, B; }
  // Con barra de título (WS_CAPTION completo): el panel del juego y el de selección de campeón no la tienen.
  public static IntPtr Find(uint pid) { IntPtr f = IntPtr.Zero; EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p);
    if (p == pid && IsWindowVisible(h) && (GetWindowLong(h, -16) & 0xC00000) == 0xC00000) { f = h; return false; } return true; }, IntPtr.Zero); return f; }
}
'@
[void][W]::SetProcessDPIAware()
$h = [W]::Find($ProcessId)
if ($h -eq [IntPtr]::Zero) { 'null'; return }
$a = $Action.Split(' ')
if ($a[0] -eq 'mover') { [void][W]::MoveWindow($h, $a[1], $a[2], $a[3], $a[4], $true) }
if ($a[0] -eq 'cerrar') { [void][W]::PostMessage($h, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) }
$r = New-Object W+R; [void][W]::GetWindowRect($h, [ref]$r); $ex = [W]::GetWindowLong($h, -20)
@{ x = $r.L; y = $r.T; w = $r.Ri - $r.L; h = $r.B - $r.T; activable = (($ex -band 0x08000000) -eq 0); encima = (($ex -band 8) -ne 0) } | ConvertTo-Json -Compress
