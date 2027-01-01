
// Deterministic boot timeline renderer. seek(t) draws the frame for time t (seconds).
const MARK_PATH = "M32 4 C32.00 17.31 42.25 15.26 50.01 28.20 A21 21 0 1 1 13.99 28.20 C21.75 15.26 32.00 17.31 32 4 Z";
const CUT_PATH = "M46.25 26.91 L43.45 22.76 L17.75 40.09 L20.55 44.24 Z";

// Layouts (px). Ring centre, drop box, wordmark, status, version.
const LAYOUTS = {
  kiosk:   { w:800,  h:480,  cx:400, cy:190, R:96,  drop:92,  wmW:176, wmY:322, stY:364, verY:452, fs:17, vfs:12, track:3 },
  desktop: { w:1920, h:1080, cx:960, cy:452, R:184, drop:176, wmW:350, wmY:700, stY:770, verY:1022, fs:27, vfs:17, track:5 },
};
const L = LAYOUTS[window.LAYOUT || 'kiosk'];

const clamp=(v,a=0,b=1)=>Math.min(b,Math.max(a,v));
const easeOut=t=>1-Math.pow(1-t,3);
const easeInOut=t=>t<.5?4*t*t*t:1-Math.pow(-2*t+2,3)/2;
const lerp=(a,b,t)=>a+(b-a)*t;

function dropSVG(id, size, ghost){
  // Real brand mark geometry (hydrotronics-mark.svg). Ghost = dim silhouette used under the liquid fill.
  const fill = ghost ? '#1B2A3D' : 'url(#'+id+'g)';
  return '<svg width="'+size+'" height="'+size+'" viewBox="0 0 64 64">'
   +'<defs><mask id="'+id+'m" maskUnits="userSpaceOnUse" x="0" y="0" width="64" height="64"><rect width="64" height="64" fill="#000"/><path d="'+MARK_PATH+'" fill="#fff"/><path d="'+CUT_PATH+'" fill="#000"/></mask>'
   +'<linearGradient id="'+id+'g" x1="8" y1="4" x2="56" y2="60" gradientUnits="userSpaceOnUse"><stop offset="0" stop-color="#2E8BFF"/><stop offset="1" stop-color="#26D0B5"/></linearGradient></defs>'
   +'<rect width="64" height="64" fill="'+fill+'" mask="url(#'+id+'m)"/></svg>';
}

function ringSVG(){
  const S = L.R*2 + 40, c = S/2, R = L.R;
  const C = 2*Math.PI*R;
  return { S, C, html:
   '<svg width="'+S+'" height="'+S+'" viewBox="0 0 '+S+' '+S+'">'
   +'<defs>'
   +'<linearGradient id="arcg" gradientUnits="userSpaceOnUse" x1="'+(c-R)+'" y1="'+(c-R)+'" x2="'+(c+R)+'" y2="'+(c+R)+'"><stop offset="0" stop-color="#2E8BFF"/><stop offset="1" stop-color="#26D0B5"/></linearGradient>'
   +'<linearGradient id="tailg" gradientUnits="userSpaceOnUse" x1="'+(c-R)+'" y1="'+(c-R)+'" x2="'+(c+R)+'" y2="'+(c+R)+'"><stop offset="0" stop-color="#2E8BFF" stop-opacity=".15"/><stop offset="1" stop-color="#26D0B5" stop-opacity=".9"/></linearGradient>'
   +'</defs>'
   +'<circle cx="'+c+'" cy="'+c+'" r="'+R+'" fill="none" stroke="rgba(255,255,255,.07)" stroke-width="'+L.track+'"/>'
   +'<g id="rot">'
   +'<circle id="tail" cx="'+c+'" cy="'+c+'" r="'+R+'" fill="none" stroke="url(#arcg)" stroke-width="'+L.track+'" stroke-linecap="round" transform="rotate(-90 '+c+' '+c+')"/>'
   +'</g>'
   +'<circle id="full" cx="'+c+'" cy="'+c+'" r="'+R+'" fill="none" stroke="url(#arcg)" stroke-width="'+L.track+'" stroke-linecap="round" transform="rotate(-90 '+c+' '+c+')" opacity="0"/>'
   +'<circle id="ready" cx="'+c+'" cy="'+c+'" r="'+R+'" fill="none" stroke="#30D158" stroke-width="'+L.track+'" opacity="0"/>'
   +'</svg>' };
}

function build(){
  const root = document.getElementById('stage');
  root.style.width = L.w+'px'; root.style.height = L.h+'px';
  const ring = ringSVG();
  window.RING = ring;
  const haloS = L.R*3.2;
  root.innerHTML =
    '<div class="boot" id="boot">'
   +'<div class="halo" id="halo" style="width:'+haloS+'px;height:'+haloS+'px;left:'+(L.cx-haloS/2)+'px;top:'+(L.cy-haloS/2)+'px"></div>'
   +'<div class="ripple" id="rip1"></div><div class="ripple" id="rip2"></div>'
   +'<div class="ring" id="ring" style="left:'+(L.cx-ring.S/2)+'px;top:'+(L.cy-ring.S/2)+'px">'+ring.html+'</div>'
   +'<div class="drop" id="drop" style="width:'+L.drop+'px;height:'+L.drop+'px;left:'+(L.cx-L.drop/2)+'px;top:'+(L.cy-L.drop/2)+'px">'
   +  '<div class="ghost">'+dropSVG('gh', L.drop, true)+'</div>'
   +  '<div class="liquid" id="liquid">'+dropSVG('lq', L.drop, false)+'<div class="meniscus" id="men"></div></div>'
   +'</div>'
   +'<img class="wm" id="wm" src="assets/hydrotronics-wordmark.svg" style="width:'+L.wmW+'px;left:'+(L.cx-L.wmW/2)+'px;top:'+L.wmY+'px">'
   +'<div class="status" id="status" style="top:'+L.stY+'px;font-size:'+L.fs+'px"></div>'
   +'<div class="ver num" id="ver" style="top:'+L.verY+'px;font-size:'+L.vfs+'px">'+(window.VERSION_TEXT || 'Hydrotronics')+'</div>'
   +'</div>'
   +'<div class="home" id="home"></div>';
  const home = document.getElementById('home');
  if (window.HOME_HTML) home.innerHTML = window.HOME_HTML;
}

// ---------- timeline ----------
// mode 'boot': full kiosk boot. mode 'loop': desktop splash loop (indeterminate).
const STEPS = [
  { t: 0.0, text: 'Starting system' },
  { t: 1.9, text: 'Connecting to garden controller' },
  { t: 3.5, text: 'Loading sensors' },
];
const T = window.TIMELINE || { ready: 4.8, hold: 1.1, fade: 0.5 };

function statusHTML(t, readyP){
  // crossfade between steps over 0.28 s
  let idx = 0; for (let i=0;i<STEPS.length;i++) if (t >= STEPS[i].t) idx = i;
  const cur = STEPS[idx];
  const fadeIn = idx===0 ? 1 : clamp((t - cur.t)/0.28);
  let html = '';
  if (idx>0 && fadeIn<1) html += '<span class="st" style="opacity:'+(1-fadeIn)+';transform:translateY('+(-6*fadeIn)+'px)">'+STEPS[idx-1].text+'</span>';
  html += '<span class="st" style="opacity:'+(fadeIn*(1-readyP))+';transform:translateY('+(6*(1-fadeIn))+'px)">'+cur.text+'</span>';
  if (readyP>0) html += '<span class="st ready" style="opacity:'+readyP+'"><svg viewBox="0 0 24 24" width="1.05em" height="1.05em" fill="none" stroke="#30D158" stroke-width="2.6" stroke-linecap="round" stroke-linejoin="round"><path d="M5 12.5l4.5 4.5L19 7.5"/></svg>Ready</span>';
  return html;
}

window.seek = function(t){
  if (!document.getElementById('boot')) build();
  const $ = id => document.getElementById(id);
  const loop = window.MODE === 'loop';
  const period = 2.0;
  const ready = loop ? Infinity : T.ready;

  // intro fade of the whole composition (first 0.45 s)
  const intro = 1;

  // ring rotation: 1 turn per 2 s, linear, phase 0 at t=0 (arc head at 12 o'clock)
  const ang = (t/period)*360;
  $('rot').setAttribute('transform','rotate('+ang+' '+(RING.S/2)+' '+(RING.S/2)+')');
  const C = RING.C;
  const arcLen = C*0.27;
  const tail = $('tail');
  tail.setAttribute('stroke-dasharray', arcLen+' '+(C-arcLen));

  // liquid level: rises with boot progress, gentle wave on the surface
  let level;
  if (loop) level = 0.60 + 0.03*Math.sin(2*Math.PI*t/period);
  else if (t < ready) level = 0.60 + 0.03*Math.sin(2*Math.PI*t/period);
  else level = lerp(0.84, 1.0, easeInOut(clamp((t-ready)/0.55)));
  const wave = Math.sin(2*Math.PI*t/period) * 1.0;
  const liq = $('liquid');
  // drop occupies y 4..60 of 64 => map level 0..1 to that span
  const topPct = ((60 - 56*level)/64)*100;
  liq.style.clipPath = 'inset(calc('+topPct+'% + '+wave+'px) 0 0 0)';

  // ready choreography
  let rp = 0, fullP = 0, greenP = 0;
  if (!loop && t >= ready){
    rp = easeOut(clamp((t-ready-0.15)/0.4));
    fullP = easeInOut(clamp((t-ready)/0.6));
    greenP = easeInOut(clamp((t-ready-0.35)/0.45));
  }
  tail.style.opacity = (1-fullP);
  const full = $('full');
  full.style.opacity = fullP*(1-greenP);
  full.setAttribute('stroke-dasharray', (C*Math.max(fullP,0.001))+' '+C);
  // continue from current arc head: rotate full ring start to arc head
  full.setAttribute('transform','rotate('+(-90+ang)+' '+(RING.S/2)+' '+(RING.S/2)+')');
  $('ready').style.opacity = greenP;

  // ripple on ready
  for (const [id, delay] of [['rip1',0.3],['rip2',99]]){
    const el = $(id);
    const p = (!loop && t>=ready) ? clamp((t-ready-delay)/0.9) : 0;
    const size = L.R*2;
    el.style.width = size+'px'; el.style.height = size+'px';
    el.style.left = (L.cx-size/2)+'px'; el.style.top = (L.cy-size/2)+'px';
    el.style.opacity = p>0 && p<1 ? (1-p)*0.38 : 0;
    el.style.transform = 'scale('+(1+0.45*easeOut(p))+')';
    el.style.borderWidth = L.track>3 ? '2px' : '1.5px';
  }

  // halo: slow breathing, brighter at ready
  const breath = 0.5 + 0.5*Math.sin(2*Math.PI*t/3.2 - Math.PI/2);
  $('halo').style.opacity = (0.55 + 0.25*breath + 0.2*greenP) * intro;

  $('status').innerHTML = (window.STATUS_TEXT ? '<span class="st">'+window.STATUS_TEXT+'</span>' : statusHTML(t, rp));
  $('wm').style.opacity = intro;
  $('drop').style.opacity = intro;
  $('ring').style.opacity = intro;
  $('status').style.opacity = intro;

  // fade to home
  let hp = 0;
  if (!loop && window.HOME_HTML){
    const f0 = ready + T.hold;
    hp = easeInOut(clamp((t - f0)/T.fade));
  }
  $('boot').style.opacity = 1-hp;
  $('home').style.opacity = hp;
  $('home').style.transform = 'scale('+(1.012 - 0.012*hp)+')';
};
window.seek(0);
