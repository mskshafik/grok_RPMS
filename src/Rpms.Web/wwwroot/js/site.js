function note(text) {
  const node = document.createElement("div");
  node.className = "note";
  node.textContent = text;
  return node;
}

function safeUrl(url) {
  if (typeof url !== "string") return "#";
  if (!url.startsWith("/") || url.startsWith("//") || url.includes("\\") || /[\u0000-\u001f]/.test(url)) return "#";
  return url;
}

function mapPopup(point) {
  const popup = document.createElement("div");
  const title = document.createElement("b");
  title.textContent = point.code == null ? "" : String(point.code);
  const name = document.createElement("div");
  name.textContent = point.name == null ? "" : String(point.name);
  const udi = point.udi === null || point.udi === undefined ? "—" : String(point.udi);
  const meta = document.createElement("div");
  meta.textContent = (point.kind || "") + " · " + (point.band || "") + " · " + udi;
  popup.append(title, name, meta);
  const id = String(point.id ?? "");
  if (/^\d+$/.test(id)) {
    const link = document.createElement("a");
    link.href = "/Elements/Details/" + id;
    link.textContent = "التفاصيل";
    popup.append(link);
  }
  return popup;
}

(() => {
  const root = document.documentElement;
  const saved = localStorage.getItem("rpms-theme");
  if (saved) root.dataset.theme = saved;
  document.getElementById("theme-btn")?.addEventListener("click", () => {
    const next = root.dataset.theme === "dark" ? "light" : "dark";
    root.dataset.theme = next;
    localStorage.setItem("rpms-theme", next);
    window.dispatchEvent(new Event("rpms-theme"));
  });
  document.getElementById("menu-btn")?.addEventListener("click", () => {
    document.getElementById("side")?.classList.toggle("open");
  });

  document.querySelectorAll("select[data-auto-submit]").forEach((select) => {
    select.addEventListener("change", () => {
      if (select.form) select.form.submit();
    });
  });
  document.querySelectorAll("[data-fill-ask]").forEach((button) => {
    button.addEventListener("click", () => {
      const ask = document.getElementById("ask-text");
      if (ask) ask.value = button.textContent || "";
    });
  });
  document.querySelectorAll("[data-print]").forEach((button) => {
    button.addEventListener("click", () => window.print());
  });

  const dialog = document.getElementById("search-dialog");
  const input = document.getElementById("search-q");
  const results = document.getElementById("search-results");
  document.getElementById("search-open")?.addEventListener("click", () => {
    dialog?.showModal();
    input?.focus();
  });
  document.addEventListener("keydown", (event) => {
    if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "k") {
      event.preventDefault();
      dialog?.showModal();
      input?.focus();
    }
  });
  let timer;
  input?.addEventListener("input", () => {
    clearTimeout(timer);
    timer = setTimeout(async () => {
      const q = input.value.trim();
      if (!results) return;
      if (!q) { results.replaceChildren(); return; }
      let hits = [];
      try {
        const response = await fetch("/search?q=" + encodeURIComponent(q), { headers: { "Accept": "application/json" } });
        if (!response.ok) throw new Error("search");
        hits = await response.json();
      } catch {
        results.replaceChildren(note("تعذر البحث."));
        return;
      }
      if (!Array.isArray(hits) || hits.length === 0) {
        results.replaceChildren(note("لا نتائج."));
        return;
      }
      const nodes = hits.map((hit) => {
        const link = document.createElement("a");
        link.className = "search-hit";
        link.href = safeUrl(hit && hit.url);
        const title = document.createElement("b");
        title.textContent = hit && hit.title ? String(hit.title) : "";
        const meta = document.createElement("div");
        meta.className = "note";
        meta.textContent = hit && hit.meta ? String(hit.meta) : "";
        link.append(title, meta);
        return link;
      });
      results.replaceChildren(...nodes);
    }, 180);
  });

  document.querySelectorAll("[data-user]").forEach(button => {
    button.addEventListener("click", () => {
      const user = document.querySelector("[name=userName]");
      const pass = document.querySelector("[name=password]");
      if (user) user.value = button.dataset.user;
      if (pass) pass.value = button.dataset.pass;
    });
  });

  window.initRpmsMap = () => {
  const mapEl = document.getElementById("map");
  const dataEl = document.getElementById("map-data");
  if (!mapEl || !dataEl || !window.L || mapEl.dataset.ready === "1") return;
  mapEl.dataset.ready = "1";
  {
    const points = JSON.parse(dataEl.textContent || "[]");
    const map = L.map(mapEl, { zoomControl: true, maxZoom: 19 });
    // OSM volunteer servers return the blocked tile when Referer is missing, and
    // CARTO's public raster CDN now requires an API key. Esri's hosted basemaps do not.
    const referrerPolicy = "strict-origin-when-cross-origin";
    const esriTile = (path, attribution) => L.tileLayer(
      "https://server.arcgisonline.com/ArcGIS/rest/services/" + path + "/MapServer/tile/{z}/{y}/{x}",
      { maxZoom: 19, attribution, referrerPolicy }
    );
    const roads = esriTile(
      "World_Street_Map",
      "Tiles &copy; Esri &mdash; Sources: Esri, HERE, Garmin, USGS, Intermap, INCREMENT P, NRCan, Esri Japan, METI, Esri China (Hong Kong), Esri Korea, Esri (Thailand), NGCC, &copy; OpenStreetMap contributors, and the GIS User Community"
    );
    const satellite = esriTile(
      "World_Imagery",
      "Tiles &copy; Esri &mdash; Source: Esri, Vantor, Earthstar Geographics, and the GIS User Community"
    );
    const darkAttr = "Tiles &copy; Esri &mdash; Esri, HERE, Garmin, &copy; OpenStreetMap contributors, and the GIS user community";
    const dark = L.layerGroup([
      esriTile("Canvas/World_Dark_Gray_Base", darkAttr),
      esriTile("Canvas/World_Dark_Gray_Reference", darkAttr)
    ]);
    const baseLayers = {
      "خريطة الطرق": roads,
      "قمر صناعي": satellite,
      "خريطة داكنة": dark
    };
    const preferredBase = () => (document.documentElement.dataset.theme === "dark" ? dark : roads);
    let followTheme = true;
    let applyingTheme = false;
    const showBase = (layer) => {
      applyingTheme = true;
      [roads, satellite, dark].forEach(candidate => {
        if (candidate !== layer && map.hasLayer(candidate)) map.removeLayer(candidate);
      });
      if (!map.hasLayer(layer)) layer.addTo(map);
      applyingTheme = false;
    };
    showBase(preferredBase());
    window.addEventListener("rpms-theme", () => {
      if (followTheme) showBase(preferredBase());
    });
    const layers = {
      Section: L.layerGroup(),
      Intersection: L.layerGroup(),
      Region: L.layerGroup(),
      LocalStreet: L.layerGroup()
    };
    const colors = { Excellent: "#16a34a", Good: "#2563eb", Acceptable: "#d97706", Poor: "#dc2626", Unknown: "#94a3b8" };
    const classColors = { A: "#7c3aed", B: "#2563eb", C: "#0f766e", D: "#b45309" };
    const mode = mapEl.dataset.color || "band";
    const bounds = [];
    points.forEach(point => {
      const color = mode === "class" ? (classColors[point.cls] || "#64748b") : (colors[point.bandKey] || "#94a3b8");
      const marker = L.circleMarker([point.lat, point.lng], { radius: 8, color, fillColor: color, fillOpacity: .9, weight: 1 });
      marker.bindPopup(mapPopup(point));
      (layers[point.kindKey] || layers.Section).addLayer(marker);
      bounds.push([point.lat, point.lng]);
    });
    const titles = { Section: "مقاطع", Intersection: "تقاطعات", Region: "مناطق", LocalStreet: "شوارع فرعية" };
    const overlay = {};
    Object.keys(layers).forEach(key => { layers[key].addTo(map); overlay[titles[key]] = layers[key]; });
    const compact = mapEl.clientHeight > 0 && mapEl.clientHeight < 420;
    L.control.layers(baseLayers, overlay, { collapsed: compact }).addTo(map);
    if (bounds.length) map.fitBounds(bounds, { padding: [30, 30] });
    else map.setView([24.7, 46.7], 11);
    // The first view fires the active base layer's add event. Only later changes are a user choice.
    map.on("baselayerchange", () => {
      if (!applyingTheme) followTheme = false;
    });
    setTimeout(() => map.invalidateSize(), 200);
  }
  };
  window.initRpmsMap();

  const ask = document.getElementById("ask-text");
  const voice = document.getElementById("voice-btn");
  const speak = document.getElementById("speak-btn");
  const Recognition = window.SpeechRecognition || window.webkitSpeechRecognition;
  if (!Recognition && voice) voice.hidden = true;
  voice?.addEventListener("click", () => {
    const rec = new Recognition();
    rec.lang = "ar-SA";
    rec.onresult = (event) => {
      if (ask) ask.value = event.results[0][0].transcript;
      ask?.form?.submit();
    };
    rec.start();
  });
  speak?.addEventListener("click", () => {
    const text = document.getElementById("last-answer")?.innerText || "";
    if (!text || !window.speechSynthesis) return;
    const utter = new SpeechSynthesisUtterance(text);
    utter.lang = "ar-SA";
    speechSynthesis.cancel();
    speechSynthesis.speak(utter);
  });
})();
