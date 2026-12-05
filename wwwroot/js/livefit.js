export function fitLive() {
var stage = document.getElementById('lv-stage');
if (!stage) return;
var frame = stage.parentElement;
var outer = frame ? frame.parentElement : null;
if (!frame || !outer) return;
var s = Math.min(outer.clientWidth / 1920, outer.clientHeight / 1080);
if (s <= 0) return;
stage.style.transform = 'scale(' + s + ')';
frame.style.width = (1920 * s) + 'px';
frame.style.height = (1080 * s) + 'px';
}

export function initLiveFit() {
window.addEventListener('resize', fitLive);
fitLive();
}

