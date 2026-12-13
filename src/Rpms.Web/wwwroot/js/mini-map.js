(() => {
  const mini = document.getElementById("mini-map");
  if (mini) {
    mini.id = "map";
    mini.dataset.color = "band";
  }
  window.initRpmsMap && window.initRpmsMap();
})();
