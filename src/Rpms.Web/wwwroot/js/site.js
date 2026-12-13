(() => {
  const root = document.documentElement;
  const palettes = ["riyadh", "command", "najd"];

  function store(key, value) {
    try { localStorage.setItem(key, value); } catch (err) { /* ignore quota / private mode */ }
  }

  function applyTheme(next) {
    const theme = next === "dark" ? "dark" : "light";
    root.dataset.theme = theme;
    store("rpms_theme", theme);
    store("rpms-theme", theme);
    window.dispatchEvent(new Event("rpms-theme"));
    syncThemeControls();
  }

  function applyPalette(next) {
    const palette = palettes.indexOf(next) >= 0 ? next : "riyadh";
    root.dataset.palette = palette;
    store("rpms_palette", palette);
    syncThemeControls();
  }

  function syncThemeControls() {
    const palette = root.dataset.palette || "riyadh";
    const theme = root.dataset.theme === "dark" ? "dark" : "light";
    document.querySelectorAll("[data-palette-choice]").forEach(button => {
      const on = button.dataset.paletteChoice === palette;
      button.classList.toggle("is-active", on);
      button.setAttribute("aria-checked", on ? "true" : "false");
    });
    document.querySelectorAll("[data-theme-choice]").forEach(button => {
      const on = button.dataset.themeChoice === theme;
      button.classList.toggle("is-active", on);
      button.setAttribute("aria-pressed", on ? "true" : "false");
    });
    const themeBtn = document.getElementById("theme-btn");
    if (themeBtn) {
      const dark = theme === "dark";
      themeBtn.setAttribute("aria-pressed", dark ? "true" : "false");
      themeBtn.setAttribute("aria-label", dark ? "التبديل إلى الوضع الفاتح" : "التبديل إلى الوضع الداكن");
    }
  }

  document.querySelectorAll("[data-palette-choice]").forEach(button => {
    button.addEventListener("click", () => applyPalette(button.dataset.paletteChoice));
  });
  document.querySelectorAll("[data-theme-choice]").forEach(button => {
    button.addEventListener("click", () => applyTheme(button.dataset.themeChoice));
  });
  document.getElementById("theme-btn")?.addEventListener("click", () => {
    applyTheme(root.dataset.theme === "dark" ? "light" : "dark");
  });
  syncThemeControls();

  const side = document.getElementById("side");
  const backdrop = document.getElementById("nav-backdrop");
  const menuBtn = document.getElementById("menu-btn");
  const collapseBtn = document.getElementById("collapse-btn");

  function setDrawer(open) {
    side?.classList.toggle("open", open);
    if (backdrop) backdrop.hidden = !open;
    document.body.classList.toggle("nav-open", open);
    menuBtn?.setAttribute("aria-expanded", open ? "true" : "false");
  }

  function setCollapsed(collapsed) {
    if (collapsed) root.setAttribute("data-nav", "collapsed");
    else root.removeAttribute("data-nav");
    store("rpms_nav", collapsed ? "collapsed" : "open");
    collapseBtn?.setAttribute("aria-expanded", collapsed ? "false" : "true");
    collapseBtn?.setAttribute("aria-label", collapsed ? "توسيع القائمة" : "طي القائمة");
  }

  menuBtn?.addEventListener("click", () => setDrawer(!side?.classList.contains("open")));
  backdrop?.addEventListener("click", () => setDrawer(false));
  collapseBtn?.addEventListener("click", () => setCollapsed(root.getAttribute("data-nav") !== "collapsed"));
  document.addEventListener("keydown", (event) => {
    if (event.key === "Escape" && side?.classList.contains("open")) setDrawer(false);
  });
  setCollapsed(root.getAttribute("data-nav") === "collapsed");

  const dialog = document.getElementById("search-dialog");
  const input = document.getElementById("search-q");
  const results = document.getElementById("search-results");
  function openSearch() {
    if (!dialog || typeof dialog.showModal !== "function") return;
    if (!dialog.open) dialog.showModal();
    input?.focus();
  }
  document.getElementById("search-open")?.addEventListener("click", openSearch);
  dialog?.addEventListener("click", (event) => {
    if (event.target === dialog) dialog.close();
  });
  document.addEventListener("keydown", (event) => {
    if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "k") {
      event.preventDefault();
      openSearch();
    }
  });

  function safeUrl(url) {
    return typeof url === "string" && url.startsWith("/") && !url.startsWith("//") ? url : "#";
  }

  function renderHits(hits) {
    if (!results) return;
    results.replaceChildren();
    if (!Array.isArray(hits) || hits.length === 0) {
      const empty = document.createElement("div");
      empty.className = "note";
      empty.textContent = "لا نتائج.";
      results.appendChild(empty);
      return;
    }
    hits.forEach(hit => {
      const link = document.createElement("a");
      link.className = "search-hit";
      link.href = safeUrl(hit && hit.url);
      const title = document.createElement("b");
      title.textContent = hit && hit.title ? String(hit.title) : "";
      const meta = document.createElement("div");
      meta.className = "note";
      meta.textContent = hit && hit.meta ? String(hit.meta) : "";
      link.append(title, meta);
      results.appendChild(link);
    });
  }

  let timer;
  input?.addEventListener("input", () => {
    clearTimeout(timer);
    timer = setTimeout(async () => {
      const q = input.value.trim();
      if (!q) { results?.replaceChildren(); return; }
      try {
        const response = await fetch("/search?q=" + encodeURIComponent(q));
        if (!response.ok) throw new Error("search");
        renderHits(await response.json());
      } catch (err) {
        if (!results) return;
        results.replaceChildren();
        const note = document.createElement("div");
        note.className = "note";
        note.textContent = "تعذر تنفيذ البحث.";
        results.appendChild(note);
      }
    }, 180);
  });

  document.querySelectorAll("[data-toggle-password]").forEach(button => {
    button.addEventListener("click", () => {
      const field = button.closest(".password-field")?.querySelector("input");
      if (!field) return;
      const show = field.type === "password";
      field.type = show ? "text" : "password";
      button.classList.toggle("is-revealed", show);
      button.setAttribute("aria-pressed", show ? "true" : "false");
      button.setAttribute("aria-label", show ? "إخفاء كلمة المرور" : "إظهار كلمة المرور");
    });
  });

  document.querySelectorAll("[data-user]").forEach(button => {
    button.addEventListener("click", () => {
      const user = document.querySelector("[name=userName]");
      const pass = document.querySelector("[name=password]");
      if (user) user.value = button.dataset.user;
      if (pass) pass.value = button.dataset.pass;
    });
  });

  function hash32(text) {
    let h = 2166136261;
    const s = text || "";
    for (let i = 0; i < s.length; i++) {
      h = (h ^ s.charCodeAt(i)) >>> 0;
      h = Math.imul(h, 16777619) >>> 0;
    }
    return h >>> 0;
  }

  function rng(key) {
    let state = hash32(key);
    return () => {
      state = (Math.imul(state, 1664525) + 1013904223) >>> 0;
      return (state >>> 8) / 16777216;
    };
  }

  const M_PER_DEG_LAT = 111320;
  function mPerDegLng(lat) { return M_PER_DEG_LAT * Math.cos(lat * Math.PI / 180); }
  function offset(lat, lng, northM, eastM) {
    return [lng + eastM / mPerDegLng(lat), lat + northM / M_PER_DEG_LAT];
  }

  function zoneFootprint(lengthKm, widthM, areaM2) {
    const width = Number(widthM) > 0 ? Number(widthM) : 8;
    let pavement = Number(areaM2) > 0 ? Number(areaM2) : Number(lengthKm) * 1000 * width;
    if (!(pavement > 0)) pavement = 20000;
    return Math.min(2400000, Math.max(450000, pavement * (160 / width)));
  }

  // Mirrors RoadGeometry in the domain so a point with only coordinates still draws a boundary.
  function synthesize(point) {
    const kind = point.kindKey || "Section";
    const next = rng(point.code || "");
    const lat = Number(point.lat), lng = Number(point.lng);
    const widthM = Number(point.widthM) || 0;
    const lengthKm = Number(point.lengthKm) || 0;
    const areaM2 = Number(point.areaM2) || 0;
    if (kind === "Region" || kind === "Intersection") {
      const area = kind === "Region" ? zoneFootprint(lengthKm, widthM, areaM2) : Math.max(areaM2, 900);
      const sides = 8;
      const jitter = kind === "Region" ? 0.34 : 0.08;
      const rotation = next() * Math.PI;
      const baseR = Math.sqrt(Math.max(area, 100) / Math.PI);
      const raw = [];
      for (let i = 0; i < sides; i++) {
        const angle = rotation + i * 2 * Math.PI / sides;
        const radius = baseR * (1 + (next() - 0.5) * jitter);
        raw.push([Math.sin(angle) * radius, Math.cos(angle) * radius]);
      }
      let shoelace = 0;
      for (let i = 0; i < raw.length; i++) {
        const a = raw[i], b = raw[(i + 1) % raw.length];
        shoelace += a[0] * b[1] - b[0] * a[1];
      }
      shoelace = Math.abs(shoelace) / 2;
      const scale = shoelace > 1 ? Math.sqrt(area / shoelace) : 1;
      const ring = raw.map(p => offset(lat, lng, p[1] * scale, p[0] * scale));
      ring.push(ring[0].slice());
      return { type: "Polygon", coordinates: [ring], widthM };
    }
    let lengthM = lengthKm * 1000;
    if (lengthM < 40) lengthM = kind === "LocalStreet" ? 160 : 450;
    const vertices = lengthM >= 3200 ? 8 : lengthM >= 1800 ? 6 : lengthM >= 700 ? 5 : 4;
    const step = lengthM / (vertices - 1);
    const axes = [0, Math.PI / 2, Math.PI / 4, 3 * Math.PI / 4];
    let heading = axes[Math.floor(next() * axes.length) % axes.length];
    heading += (next() - 0.5) * 0.2;
    const roadClass = point.cls || "C";
    const wobble = kind === "LocalStreet" ? 0.72 : (roadClass === "A" || roadClass === "B" ? 0.26 : 0.42);
    const rawLine = [];
    let east = 0, north = 0;
    for (let i = 0; i < vertices; i++) {
      rawLine.push([east, north]);
      if (i === vertices - 1) break;
      heading += (next() - 0.5) * wobble;
      east += Math.sin(heading) * step;
      north += Math.cos(heading) * step;
    }
    const midEast = rawLine.reduce((sum, p) => sum + p[0], 0) / rawLine.length;
    const midNorth = rawLine.reduce((sum, p) => sum + p[1], 0) / rawLine.length;
    return {
      type: "LineString",
      coordinates: rawLine.map(p => offset(lat, lng, p[1] - midNorth, p[0] - midEast)),
      widthM: widthM || (kind === "LocalStreet" ? 8 : 12)
    };
  }

  function parseGeometry(point) {
    // An empty string means the server has no surveyed geometry. Do not invent a corridor.
    if (point && point.geojson === "") return null;
    const raw = point && point.geojson;
    if (raw) {
      try {
        const gj = typeof raw === "string" ? JSON.parse(raw) : raw;
        const geom = gj && gj.type === "Feature" ? gj.geometry : gj;
        if (geom && (geom.type === "LineString" || geom.type === "Polygon") && geom.coordinates) {
          const fromProps = gj && gj.properties ? Number(gj.properties.widthM) : NaN;
          return {
            type: geom.type,
            coordinates: geom.coordinates,
            widthM: Number.isFinite(fromProps) ? fromProps : Number(point.widthM) || 0
          };
        }
      } catch (err) { /* use coordinates below */ }
    }
    if (!point || !Number.isFinite(Number(point.lat)) || !Number.isFinite(Number(point.lng))) return null;
    return synthesize(point);
  }

  function latLngs(coords) {
    return (coords || [])
      .map(c => [Number(c[1]), Number(c[0])])
      .filter(p => Number.isFinite(p[0]) && Number.isFinite(p[1]) && Math.abs(p[0]) <= 90 && Math.abs(p[1]) <= 180);
  }

  function ringLatLngs(coordinates) {
    const ring = latLngs(coordinates && coordinates[0]);
    if (ring.length > 1) {
      const a = ring[0], b = ring[ring.length - 1];
      if (a[0] === b[0] && a[1] === b[1]) ring.pop();
    }
    return ring;
  }

  function parseRing(raw) {
    if (!raw) return null;
    try {
      const gj = typeof raw === "string" ? JSON.parse(raw) : raw;
      const geom = gj && gj.type === "Feature" ? gj.geometry : gj;
      if (!geom || geom.type !== "Polygon") return null;
      const ring = ringLatLngs(geom.coordinates);
      return ring.length >= 3 ? ring : null;
    } catch (err) { return null; }
  }

  function corridorRing(line, widthM) {
    const half = Math.max(Number(widthM) || 8, 4) / 2;
    if (line.length < 2) return null;
    const left = [], right = [];
    for (let i = 0; i < line.length; i++) {
      const prev = line[Math.max(0, i - 1)];
      const next = line[Math.min(line.length - 1, i + 1)];
      const north = (next[0] - prev[0]) * M_PER_DEG_LAT;
      const east = (next[1] - prev[1]) * mPerDegLng(line[i][0]);
      const len = Math.hypot(north, east) || 1;
      const northU = north / len, eastU = east / len;
      const lat = line[i][0], lng = line[i][1];
      const mLng = mPerDegLng(lat);
      left.push([lat + (eastU * half) / M_PER_DEG_LAT, lng + (-northU * half) / mLng]);
      right.push([lat + (-eastU * half) / M_PER_DEG_LAT, lng + (northU * half) / mLng]);
    }
    return left.concat(right.reverse());
  }

  function esc(value) {
    return String(value ?? "").replace(/[&<>"']/g, ch => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", "\"": "&quot;", "'": "&#39;" }[ch]));
  }

  function oneDecimal(value) {
    if (value == null || value === "") return null;
    const n = Number(value);
    return Number.isFinite(n) ? n.toFixed(1) : null;
  }

  function popupHtml(point) {
    const pci = oneDecimal(point.pci);
    const udi = oneDecimal(point.udi) ?? "—";
    return `<b>${esc(point.code)}</b><br>${esc(point.name)}<br>${esc(point.kind)} · ${esc(point.band)} · ${udi}${pci ? " · PCI " + pci : ""}<br><a href="/Elements/Details/${encodeURIComponent(point.id)}">التفاصيل</a>`;
  }

  function shade(hex, amount) {
    const n = parseInt(String(hex).replace("#", ""), 16);
    if (!Number.isFinite(n)) return hex;
    const channel = (shift) => Math.max(0, Math.min(255, ((n >> shift) & 255) + amount));
    return "#" + [channel(16), channel(8), channel(0)].map(v => v.toString(16).padStart(2, "0")).join("");
  }

  window.initRpmsMap = () => {
  const mapEl = document.getElementById("map");
  const dataEl = document.getElementById("map-data");
  if (!mapEl || !dataEl || !window.L || mapEl.dataset.ready === "1") return;
  mapEl.dataset.ready = "1";
  {
    let payload = [];
    try { payload = JSON.parse(dataEl.textContent || "[]"); } catch (err) { payload = []; }
    const points = Array.isArray(payload) ? payload : (payload.elements || []);
    const municipalities = Array.isArray(payload) ? [] : (payload.municipalities || []);
    const sectors = Array.isArray(payload) ? [] : (payload.sectors || []);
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
    ["sectors", "munis", "regions", "roads", "junctions"].forEach((name, index) => {
      const pane = map.createPane(name);
      pane.style.zIndex = String(410 + index * 10);
      pane.style.pointerEvents = "none";
    });
    const layers = {
      Section: L.layerGroup(),
      Intersection: L.layerGroup(),
      Region: L.layerGroup(),
      LocalStreet: L.layerGroup()
    };
    const sectorLayer = L.layerGroup();
    const muniLayer = L.layerGroup();
    const token = (name, fallback) => {
      const value = getComputedStyle(document.documentElement).getPropertyValue(name).trim();
      return value || fallback;
    };
    const colors = {
      Excellent: token("--pci-excellent", "#16A34A"),
      Good: token("--pci-good", "#0284C7"),
      Acceptable: token("--pci-fair", "#D97706"),
      Poor: token("--pci-poor", "#DC2626"),
      Unknown: token("--pci-unknown", "#64748B")
    };
    const classColors = {
      A: token("--class-a", "#7c3aed"),
      B: token("--class-b", "#2563eb"),
      C: token("--class-c", "#0f766e"),
      D: token("--class-d", "#b45309")
    };
    const mode = mapEl.dataset.color || "band";
    const colorOf = (point) => mode === "class" ? (classColors[point.cls] || "#64748b") : (colors[point.bandKey] || "#94a3b8");
    const bounds = [];
    const roadRecords = [];

    function roadWeights(widthM, kind, zoom, hot) {
      const width = Number(widthM) || (kind === "LocalStreet" ? 8 : 12);
      let stroke = (kind === "LocalStreet" ? 3.6 : 5.2) + Math.min(2.2, width / 9);
      if (zoom >= 16) stroke *= 0.7;
      else if (zoom >= 15) stroke *= 0.86;
      if (hot) stroke += 2.6;
      return { stroke, white: stroke + 2.6, casing: stroke + 5.2 };
    }

    function paintRoad(record, hot) {
      const zoom = map.getZoom() || 12;
      const weight = roadWeights(record.widthM, record.kind, zoom, hot);
      record.casing.setStyle({ weight: weight.casing });
      record.white.setStyle({ weight: weight.white });
      record.color.setStyle({ weight: weight.stroke });
      if (record.foot) record.foot.setStyle({ fillOpacity: hot ? 0.45 : 0.24, weight: hot ? 2.5 : 1.5 });
      record.hot = hot;
      if (hot) {
        record.casing.bringToFront();
        record.white.bringToFront();
        record.color.bringToFront();
        if (record.hit) record.hit.bringToFront();
      }
    }

    function watch(targets, onHot) {
      let timer = null;
      targets.forEach(layer => {
        layer.on("mouseover", () => { clearTimeout(timer); onHot(true); });
        layer.on("mouseout", () => { timer = setTimeout(() => onHot(false), 80); });
      });
    }

    function addRoad(point, line, color, group) {
      const widthM = point._geom.widthM || point.widthM;
      const pane = "roads";
      const footRing = corridorRing(line, widthM);
      let foot = null;
      if (footRing && footRing.length >= 4) {
        foot = L.polygon(footRing, {
          pane, color: shade(color, -40), weight: 1.5, opacity: 0.95,
          fillColor: color, fillOpacity: 0.24, lineJoin: "round"
        });
        group.addLayer(foot);
      }
      const casing = L.polyline(line, { pane, color: "#0f172a", weight: 10, opacity: 0.9, lineCap: "round", lineJoin: "round", interactive: false });
      const white = L.polyline(line, { pane, color: "#ffffff", weight: 7.5, opacity: 0.96, lineCap: "round", lineJoin: "round", interactive: false });
      const stroke = L.polyline(line, { pane, color, weight: 5, opacity: 1, lineCap: "round", lineJoin: "round", interactive: false });
      const hit = L.polyline(line, { pane, color, weight: 18, opacity: 0.01, lineCap: "round", lineJoin: "round" });
      group.addLayer(casing);
      group.addLayer(white);
      group.addLayer(stroke);
      group.addLayer(hit);
      const record = { casing, white, color: stroke, foot, hit, widthM, kind: point.kindKey, hot: false };
      roadRecords.push(record);
      const html = popupHtml(point);
      const tip = `<b>${esc(point.code)}</b> ${esc(point.name)}`;
      const targets = foot ? [foot, hit] : [hit];
      targets.forEach(layer => layer.bindPopup(html));
      hit.bindTooltip(tip, { sticky: true, opacity: 0.96, direction: "top" });
      watch(targets, hot => paintRoad(record, hot));
      line.forEach(p => bounds.push(p));
    }

    function addArea(point, ring, color, group, pane, junction) {
      const html = popupHtml(point);
      const tip = `<b>${esc(point.code)}</b> ${esc(point.name)}`;
      const halo = L.polygon(ring, { pane, color: "#ffffff", weight: junction ? 6 : 8, opacity: 0.95, fill: false, interactive: false });
      const edge = L.polygon(ring, { pane, color: "#0f172a", weight: junction ? 4 : 5.5, opacity: 0.82, fill: false, interactive: false });
      const fillOpacity = junction ? 0.58 : 0.34;
      const fill = L.polygon(ring, {
        pane, color, weight: junction ? 2.5 : 3, opacity: 1,
        fillColor: color, fillOpacity, lineJoin: "round"
      });
      group.addLayer(halo);
      group.addLayer(edge);
      group.addLayer(fill);
      const targets = [fill];
      const center = [
        ring.reduce((sum, p) => sum + p[0], 0) / ring.length,
        ring.reduce((sum, p) => sum + p[1], 0) / ring.length
      ];
      let haloDot = null, ringDot = null;
      if (junction) {
        haloDot = L.circleMarker(center, { pane, radius: 16, color, weight: 2, opacity: 0.95, fillColor: color, fillOpacity: 0.16 });
        ringDot = L.circleMarker(center, { pane, radius: 8, color, weight: 3, opacity: 1, fillColor: "#ffffff", fillOpacity: 0.97 });
        group.addLayer(haloDot);
        group.addLayer(ringDot);
        targets.push(haloDot, ringDot);
      }
      targets.forEach(layer => layer.bindPopup(html));
      fill.bindTooltip(tip, { sticky: true, opacity: 0.96, direction: "top" });
      watch(targets, hot => {
        fill.setStyle({ weight: hot ? 4.5 : (junction ? 2.5 : 3), fillOpacity: hot ? Math.min(0.78, fillOpacity + 0.2) : fillOpacity });
        if (haloDot) haloDot.setStyle({ radius: hot ? 19 : 16, fillOpacity: hot ? 0.28 : 0.16 });
        if (ringDot) ringDot.setStyle({ radius: hot ? 10 : 8, weight: hot ? 4 : 3 });
        if (hot) {
          fill.bringToFront();
          if (ringDot) ringDot.bringToFront();
        }
      });
      ring.forEach(p => bounds.push(p));
    }

    sectors.forEach(item => {
      const ring = parseRing(item.geojson);
      if (!ring) return;
      const poly = L.polygon(ring, {
        pane: "sectors", color: "#5b46e8", weight: 2.5, opacity: 0.9, dashArray: "10 7",
        fillColor: "#5b46e8", fillOpacity: 0.04
      });
      poly.bindPopup(`<b>${esc(item.name)}</b>`);
      poly.bindTooltip(esc(item.name), { sticky: true, direction: "center", opacity: 0.9 });
      sectorLayer.addLayer(poly);
      ring.forEach(p => bounds.push(p));
    });
    municipalities.forEach(item => {
      const ring = parseRing(item.geojson);
      if (!ring) return;
      const poly = L.polygon(ring, {
        pane: "munis", color: "#1e3a5f", weight: 2, opacity: 0.95, dashArray: "7 5",
        fillColor: "#64748b", fillOpacity: 0.06
      });
      const caption = item.sector ? `<b>${esc(item.name)}</b><br>${esc(item.sector)}` : `<b>${esc(item.name)}</b>`;
      poly.bindPopup(caption);
      poly.bindTooltip(esc(item.name), { sticky: true, direction: "center", opacity: 0.92 });
      muniLayer.addLayer(poly);
      ring.forEach(p => bounds.push(p));
    });

    points.forEach(point => {
      const color = colorOf(point);
      const geom = parseGeometry(point);
      point._geom = geom || { widthM: point.widthM };
      const group = layers[point.kindKey] || layers.Section;
      if (geom && geom.type === "LineString") {
        const line = latLngs(geom.coordinates);
        if (line.length >= 2) { addRoad(point, line, color, group); return; }
      }
      if (geom && geom.type === "Polygon") {
        const ring = ringLatLngs(geom.coordinates);
        if (ring.length >= 3) {
          addArea(point, ring, color, group, point.kindKey === "Intersection" ? "junctions" : point.kindKey === "Region" ? "regions" : "roads", point.kindKey === "Intersection");
          return;
        }
      }
      const lat = Number(point.lat), lng = Number(point.lng);
      if (!Number.isFinite(lat) || !Number.isFinite(lng) || Math.abs(lat) < 1 || Math.abs(lng) < 1) return;
      // The operational catalog is tens of thousands of rows. Markers are for a single
      // element or the small demo set; the overview map draws surveyed shapes only.
      if (points.length >= 400) return;
      const marker = L.circleMarker([lat, lng], { radius: 8, color, fillColor: color, fillOpacity: 0.9, weight: 1, pane: "junctions" });
      marker.bindPopup(popupHtml(point));
      group.addLayer(marker);
      bounds.push([lat, lng]);
    });
    const titles = { Section: "مقاطع", Intersection: "تقاطعات", Region: "مناطق", LocalStreet: "شوارع فرعية" };
    const overlay = {};
    ["Section", "Intersection", "Region", "LocalStreet"].forEach(key => { overlay[titles[key]] = layers[key]; });
    if (municipalities.length) overlay["حدود البلديات"] = muniLayer;
    if (sectors.length) overlay["حدود القطاعات"] = sectorLayer;
    if (sectors.length) sectorLayer.addTo(map);
    if (municipalities.length) muniLayer.addTo(map);
    layers.Region.addTo(map);
    layers.LocalStreet.addTo(map);
    layers.Section.addTo(map);
    layers.Intersection.addTo(map);
    const compact = mapEl.clientHeight > 0 && mapEl.clientHeight < 420;
    L.control.layers(baseLayers, overlay, { collapsed: compact }).addTo(map);
    const fit = () => {
      if (bounds.length) map.fitBounds(bounds, { padding: [32, 32], maxZoom: points.length === 1 ? 17 : 15 });
      else map.setView([24.7, 46.7], 11);
    };
    const sized = mapEl.clientWidth > 40 && mapEl.clientHeight > 40;
    fit();
    const refreshRoads = () => roadRecords.forEach(record => paintRoad(record, record.hot));
    refreshRoads();
    map.on("zoomend", refreshRoads);
    // The first view fires the active base layer's add event. Only later changes are a user choice.
    map.on("baselayerchange", () => {
      if (!applyingTheme) followTheme = false;
    });
    setTimeout(() => {
      map.invalidateSize();
      if (!sized) fit();
      refreshRoads();
    }, 200);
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
