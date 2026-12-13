/* Apply palette and color mode before first paint. No inline script required. */
(function () {
  var root = document.documentElement;
  var palette = "riyadh";
  var theme = "light";
  try {
    var storedPalette = localStorage.getItem("rpms_palette");
    var storedTheme = localStorage.getItem("rpms_theme");
    if (storedPalette === "riyadh" || storedPalette === "command" || storedPalette === "najd") {
      palette = storedPalette;
    }
    if (storedTheme === "light" || storedTheme === "dark") {
      theme = storedTheme;
    } else {
      var legacy = localStorage.getItem("rpms-theme");
      if (legacy === "light" || legacy === "dark") theme = legacy;
      else if (window.matchMedia && window.matchMedia("(prefers-color-scheme: dark)").matches) theme = "dark";
    }
    if (localStorage.getItem("rpms_nav") === "collapsed") root.setAttribute("data-nav", "collapsed");
  } catch (err) { /* private mode: keep defaults */ }
  root.setAttribute("data-palette", palette);
  root.setAttribute("data-theme", theme);
})();
