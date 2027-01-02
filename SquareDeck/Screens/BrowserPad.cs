namespace SquareDeck.Screens;

/// <summary>
/// The controller, read by the web page itself (the browser's own Gamepad API) and passed to SquareDeck. While a page has
/// the focus Windows can keep the controller from the window around it, so the browser page seemed not to hear it.
/// SquareDeck only uses these when it doesn't hear the controller itself (see BrowserScreen.OnPagePad).
/// </summary>
internal static class BrowserPad
{
    public const string Prefix = "sdb:";

    public const string Script = """
(function () {
  if (window.top !== window || window.__sdbpad) return;
  window.__sdbpad = 1;
  var names = { 0: 'Accept', 1: 'Back', 2: 'X', 3: 'Y', 4: 'LB', 5: 'RB', 6: 'LT', 7: 'RT', 8: 'View', 9: 'Start', 12: 'Up', 13: 'Down', 14: 'Left', 15: 'Right' };
  var was = {}, next = {}, stick = false, r3 = false;
  function post(m) { try { window.chrome.webview.postMessage('sdb:' + m); } catch (e) { } }
  function tick() {
    try {
      var pads = navigator.getGamepads ? navigator.getGamepads() : [], now = performance.now(), on = {}, rx = 0, ry = 0, press = false, any = false;
      for (var i = 0; i < pads.length; i++) {
        var p = pads[i]; if (!p || !p.connected) continue; any = true;
        for (var b in names) if (p.buttons[b] && (p.buttons[b].pressed || p.buttons[b].value > 0.5)) on[names[b]] = 1;
        if (p.buttons[11] && p.buttons[11].pressed) press = true;
        var x = p.axes[0] || 0, y = p.axes[1] || 0;
        if (Math.abs(x) > 0.55 || Math.abs(y) > 0.55) { if (Math.abs(x) > Math.abs(y)) on[x > 0 ? 'Right' : 'Left'] = 1; else on[y > 0 ? 'Down' : 'Up'] = 1; }
        if (!rx && Math.abs(p.axes[2] || 0) > 0.27) rx = p.axes[2];
        if (!ry && Math.abs(p.axes[3] || 0) > 0.27) ry = p.axes[3];
      }
      for (var n in on) {
        var repeats = n === 'Up' || n === 'Down' || n === 'Left' || n === 'Right';
        if (!was[n]) { next[n] = now + 420; post('b|' + n); }
        else if (repeats && now >= next[n]) { next[n] = now + 130; post('b|' + n); }
      }
      was = on;
      if (rx || ry || press !== r3 || stick) { post('s|' + rx.toFixed(3) + '|' + (-ry).toFixed(3) + '|' + (press ? 1 : 0)); stick = !!(rx || ry); r3 = press; }
      if (any) requestAnimationFrame(tick); else setTimeout(tick, 500);
    } catch (e) { setTimeout(tick, 1000); }
  }
  tick();
})();
""";
}
