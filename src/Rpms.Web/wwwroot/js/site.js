(() => {
  const root = document.documentElement;
  const saved = localStorage.getItem("rpms-theme");
  if (saved) root.dataset.theme = saved;
  document.getElementById("theme-btn")?.addEventListener("click", () => {
    const next = root.dataset.theme === "dark" ? "light" : "dark";
    root.dataset.theme = next;
    localStorage.setItem("rpms-theme", next);
  });
  document.getElementById("menu-btn")?.addEventListener("click", () => {
    document.getElementById("side")?.classList.toggle("open");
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
      if (!q) { results.innerHTML = ""; return; }
      const response = await fetch("/search?q=" + encodeURIComponent(q));
      const hits = await response.json();
      results.innerHTML = hits.map(hit =>
        `<a class="search-hit" href="${hit.url}"><b>${hit.title}</b><div class="note">${hit.meta}</div></a>`
      ).join("") || `<div class="note">لا نتائج.</div>`;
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
    const map = L.map(mapEl, { zoomControl: true });
    L.tileLayer("https://tile.openstreetmap.org/{z}/{x}/{y}.png", {
      maxZoom: 18,
      attribution: "&copy; OpenStreetMap"
    }).addTo(map);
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
      marker.bindPopup(`<b>${point.code}</b><br>${point.name}<br>${point.kind} · ${point.band} · ${point.udi ?? "—"}<br><a href="/Elements/Details/${point.id}">التفاصيل</a>`);
      (layers[point.kindKey] || layers.Section).addLayer(marker);
      bounds.push([point.lat, point.lng]);
    });
    const titles = { Section: "مقاطع", Intersection: "تقاطعات", Region: "مناطق", LocalStreet: "شوارع فرعية" };
    const overlay = {};
    Object.keys(layers).forEach(key => { layers[key].addTo(map); overlay[titles[key]] = layers[key]; });
    L.control.layers(null, overlay, { collapsed: false }).addTo(map);
    if (bounds.length) map.fitBounds(bounds, { padding: [30, 30] });
    else map.setView([24.7, 46.7], 11);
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
