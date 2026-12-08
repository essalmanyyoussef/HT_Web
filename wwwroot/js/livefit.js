export function fitLive() {
 var stage = document.getElementById('lv-stage');
 if (!stage) return;
 var frame = stage.parentElement;
 var outer = frame ? frame.parentElement : null;
 if (!frame || !outer) return;
 var main = outer.closest('.mud-main-content');
 var vw = window.innerWidth, vh = window.innerHeight;
 outer.style.marginLeft = '0px';
 outer.style.width = '';
 var nat = outer.getBoundingClientRect();
 var left = main ? main.getBoundingClientRect().left : 0;
 var right = main ? main.getBoundingClientRect().right : vw;
 outer.style.marginLeft = (left - nat.left) + 'px';
 outer.style.width = Math.max(320, right - left) + 'px';
 var pb = main ? (parseFloat(getComputedStyle(main).paddingBottom) || 0) : 0;
 var top = nat.top + window.scrollY;
 var h = Math.max(420, vh - top);
 outer.style.height = h + 'px';
 outer.style.marginBottom = (-pb) + 'px';
 var w = outer.clientWidth;
 var s = w / 1920;
 var dw = 1920, dh = h / s;
 if (dh < 1080) { s = h / 1080; dw = w / s; dh = 1080; } // lx-fix54: never shorter than 1080 design px
 if (s <= 0) return;
 stage.style.width = dw + 'px';
 stage.style.height = dh + 'px';
 stage.style.transform = 'scale(' + s + ')';
 frame.style.width = w + 'px';
 frame.style.height = h + 'px';
}

export function initLiveFit() {
 window.addEventListener('resize', fitLive);
 var main = document.querySelector('.mud-main-content');
 if (main && window.ResizeObserver) { new ResizeObserver(function () { fitLive(); }).observe(main); }
 fitLive();
 setTimeout(fitLive, 300);
 setTimeout(fitLive, 1500);
}

