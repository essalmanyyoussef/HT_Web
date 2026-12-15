let gridFitObserver = null;
let gridFitTimer = null;

function gridFitAll() {
  document.querySelectorAll('.compact-grid').forEach(function (grid) {
    var container = grid.querySelector('.mud-table-container');
    var table = grid.querySelector('table');
    if (!container || !table) return;
    grid.style.removeProperty('--grid-fs');
    var cell = table.querySelector('td, th');
    var ceil = cell ? (parseFloat(getComputedStyle(cell).fontSize) || 12.16) : 12.16;
    var fs = ceil;
    grid.style.setProperty('--grid-fs', fs + 'px');
    grid.style.setProperty('--grid-hfs', (fs * 0.92).toFixed(2) + 'px');
    var avail = container.clientWidth;
    var guard = 80;
    while (table.scrollWidth > avail && fs > 9 && guard-- > 0) {
      fs = Math.max(9, fs - 0.2);
      grid.style.setProperty('--grid-fs', fs + 'px');
      grid.style.setProperty('--grid-hfs', (fs * 0.92).toFixed(2) + 'px');
    }
  });
}

function gridFitSchedule() {
  clearTimeout(gridFitTimer);
  gridFitTimer = setTimeout(gridFitAll, 80);
}

export function initGridFit() {
  window.addEventListener('resize', gridFitSchedule);
  if (!gridFitObserver) {
    gridFitObserver = new MutationObserver(gridFitSchedule);
    gridFitObserver.observe(document.body, { childList: true, subtree: true });
  }
  gridFitAll();
}