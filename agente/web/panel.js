// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
'use strict';
{
  // Los textos se piden por su versión en español, como en el resto del panel. Ver Textos() en agente/Web.Vista.cs.
  let textos = {}, idioma = 'es', yo = null, servidores = [], fuente = null, viendo = '', pagina = 'servidores', radar = null, cerrarRegistro = null;
  const T = (t, ...v) => (textos[t] ?? t).replace(/\{(\d)\}/g, (_, i) => v[i]);
  const $ = id => document.getElementById(id);
  /** Crea un elemento. Lo que llega del servidor entra siempre como texto, nunca como HTML. */
  const e = (que, con = {}, ...hijos) => {
    const [nombre, ...clases] = que.split('.'), n = document.createElement(nombre); if (clases.length) n.className = clases.join(' ');
    for (const [k, v] of Object.entries(con)) if (k.startsWith('on')) n.addEventListener(k.slice(2), v); else if (k in n && k !== 'list') n[k] = v; else n.setAttribute(k, v);
    n.append(...hijos.filter(h => h != null)); return n;
  };
  const placa = (texto, al, clase = '') => e('button.placa' + clase, { type: 'button', onclick: al }, texto);

  async function pedir(ruta, con) {
    let r;
    try { r = await fetch('/v1/' + ruta, con ? { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-Panel': '1' }, body: JSON.stringify(con) } : {}); }
    catch { throw new Error(T('Sin conexión con el PC. Lo vuelvo a intentar...')); }
    if (r.ok) return r.headers.get('Content-Type')?.startsWith('image/') ? r : r.json();
    const t = (await r.json().catch(() => ({}))).fallo ?? 'HTTP ' + r.status;
    if (r.status === 401 && yo) { yo = null; entrada(); }
    throw new Error(t);
  }
  let reloj; function decir(t, mal = false) { const n = $('nota'); n.textContent = t; n.className = mal ? 'si mal' : 'si'; clearTimeout(reloj); reloj = setTimeout(() => n.className = '', mal ? 6000 : 2200); }

  function preguntar(t, si, clase = '.laton') {
    return new Promise(listo => {
      const c = $('caja'); let va = false;
      // El cierre de la ventana anterior puede llegar tarde, con esta ya abierta: ese no cuenta.
      const fin = () => { if (c.open) return; c.removeEventListener('close', fin); listo(va); };
      c.replaceChildren(e('p', {}, t), e('div.acciones', {}, placa(T('Cancelar'), () => c.close()), placa(si, () => { va = true; c.close(); }, clase))); c.addEventListener('close', fin); c.showModal();
    });
  }
  const personas = s => s.jugadores.filter(j => !j.bot).length;
  const dentro = s => personas(s) === 0 ? '' : ' ' + (personas(s) === 1 ? T('Hay 1 jugador dentro.') : T('Hay {0} jugadores dentro.', personas(s)));
  const estado = s => T({ apagado: 'Apagado', iniciando: 'Iniciando...', encendido: 'Encendido', deteniendo: 'Deteniendo...' }[s.estado]);
  function rato(desde) { const m = Math.floor((Date.now() - desde) / 60000); return m < 1 ? '< 1 min' : m < 60 ? m + ' min' : m < 1440 ? `${Math.floor(m / 60)} h ${m % 60} min` : `${Math.floor(m / 1440)} d ${Math.floor(m / 60) % 24} h`; }

  async function hacer(s, que, con = {}) {
    const n = servidores.find(x => x.id === s.id); if (n) n.ocupado = true; pintar();
    try { await pedir(`servidores/${s.id}/${que}`, con); decir(T('Listo.')); } catch (x) { decir(x.message, true); }
  }
  const detener = async s => { if (await preguntar(T('¿Detener {0}?', s.nombre) + dentro(s), T('Detener'), '.rojo')) hacer(s, 'detener'); };
  const reiniciar = async s => { if (await preguntar(T('¿Reiniciar {0}? Los jugadores tendrán que volver a entrar.', s.nombre) + dentro(s), T('Reiniciar'))) hacer(s, 'reiniciar'); };
  const expulsar = async (s, j) => { if (await preguntar(T('¿Expulsar a {0}? Podrá volver a entrar.', j.nombre), T('Expulsar'), '.rojo')) hacer(s, 'expulsar', { jugador: j.nombre }); };

  async function elegirMapa(s) {
    const c = $('caja'), lista = e('div.lista'), busca = e('input', { type: 'search', placeholder: T('Buscar mapa'), 'aria-label': T('Buscar mapa'), autocomplete: 'off' }); let mapas;
    try { mapas = await pedir(`servidores/${s.id}/mapas`); } catch (x) { return decir(x.message, true); }
    const llenar = () => {
      const q = busca.value.trim().toLowerCase(), v = mapas.filter(m => (m.nombre + ' ' + m.id + ' ' + m.grupo).toLowerCase().includes(q));
      lista.replaceChildren(...v.map(m => e('button.opcion' + (m.id === s.mapa ? '.puesto' : ''), { type: 'button', onclick: async () => { c.close(); const on = s.estado !== 'apagado'; if (!on || await preguntar(T('¿Pasar a {0}?', m.nombre) + dentro(s), T('Cambiar'))) hacer(s, 'mapa', { mapa: m.id }); } }, e('b', {}, m.nombre), e('small', {}, m.id + '  ·  ' + m.grupo))));
      if (!v.length) lista.append(e('p.suave', {}, T('Ningún mapa con ese nombre.')));
    };
    busca.addEventListener('input', llenar); llenar(); // El foco va al título: si fuera a la caja de buscar, el teclado taparía la lista.
    c.replaceChildren(e('h2', { tabIndex: -1, autofocus: true }, T('Cambiar de mapa')), busca, lista, e('div.acciones', {}, placa(T('Cerrar'), () => c.close()))); c.showModal(); lista.querySelector('.puesto')?.scrollIntoView({ block: 'center' });
  }

  // ---------- el mapa en vivo ----------

  /** El plano con los jugadores encima. Un dedo mueve, dos acercan, y tocar un punto lo sigue. */
  class Radar {
    constructor(lienzo, aviso, s) {
      Object.assign(this, { lienzo, aviso, s, porPiso: s.porPisos, nombres: true, otros: true, sigue: null, puntos: [], antes: [], llego: 0, cx: 0, cy: 0, escala: 0, zona: null, foto: null, nivel: null, pedido: '', mapa: '', dedos: new Map(), vivo: true });
      const o = (n, f) => lienzo.addEventListener(n, f);
      o('pointerdown', x => { lienzo.setPointerCapture(x.pointerId); this.dedos.set(x.pointerId, [x.offsetX, x.offsetY]); this.movio = this.dedos.size > 1; this.total = 0; });
      o('pointermove', x => this.mover(x)); o('pointerup', x => { const toque = this.dedos.delete(x.pointerId) && !this.movio && !this.dedos.size; if (toque) this.tocar(x.offsetX, x.offsetY); }); o('pointercancel', x => this.dedos.delete(x.pointerId));
      o('wheel', x => { x.preventDefault(); this.acercar(x.deltaY < 0 ? 1.25 : .8, x.offsetX, x.offsetY); });
      const paso = () => { if (!this.vivo) return; this.dibujar(); requestAnimationFrame(paso); }; requestAnimationFrame(paso);
    }
    get w() { return this.lienzo.clientWidth; } get h() { return this.lienzo.clientHeight; }
    get minima() { const z = this.zona; return Math.min(this.w / (z[2] - z[0]), this.h / (z[3] - z[1])); }
    verTodo() { this.sigue = null; if (!this.zona) return; const z = this.zona; [this.cx, this.cy, this.escala] = [(z[0] + z[2]) / 2, (z[1] + z[3]) / 2, this.minima]; }
    acercar(f, x = this.w / 2, y = this.h / 2) {
      if (!this.zona) return; if (this.sigue != null) [x, y] = [this.w / 2, this.h / 2];
      const mx = this.cx + (x - this.w / 2) / this.escala, my = this.cy - (y - this.h / 2) / this.escala; this.escala = Math.min(Math.max(this.escala * f, this.minima), this.minima * 14);
      this.cx = mx - (x - this.w / 2) / this.escala; this.cy = my + (y - this.h / 2) / this.escala;
    }
    mover(x) {
      const a = this.dedos.get(x.pointerId); if (!a) return; const b = [x.offsetX, x.offsetY];
      if (this.dedos.size > 1) { const o = [...this.dedos].find(([k]) => k !== x.pointerId)[1], d = (p, q) => Math.hypot(p[0] - q[0], p[1] - q[1]); if (d(a, o) > 8) this.acercar(d(b, o) / d(a, o), (b[0] + o[0]) / 2, (b[1] + o[1]) / 2); }
      else { this.total += Math.hypot(b[0] - a[0], b[1] - a[1]); if (this.total < 8) return; this.movio = true; if (this.sigue != null) { this.sigue = null; this.contar(); } if (this.zona) { this.cx -= (b[0] - a[0]) / this.escala; this.cy += (b[1] - a[1]) / this.escala; } }
      this.dedos.set(x.pointerId, b);
    }
    tocar(x, y) { let m = 30, q = null; for (const p of this.situados()) { const [a, b] = this.en(p.x, p.y), d = Math.hypot(a - x, b - y) - (p.persona ? 8 : 0); if (p.vivo && d < m) [m, q] = [d, p]; } if (q) this.seguir(q.num); }
    seguir(n) { this.sigue = this.sigue === n ? null : n; if (this.sigue != null && this.zona) this.escala = Math.max(this.escala, this.minima * 3.2); this.contar(); }
    en(x, y) { return [(x - this.cx) * this.escala + this.w / 2, (this.cy - y) * this.escala + this.h / 2]; }
    llega(v) {
      if (v.mapa !== this.mapa) this.puntos = []; this.antes = this.puntos; this.llego = performance.now(); this.recibido = true;
      this.puntos = v.puntos.map(([tipo, num, equipo, salud, giro, x, y, z, nombre, clase, sinClase]) => ({ tipo, num, equipo, salud, giro, x, y, z, nombre, clase, persona: tipo === 'J', vivo: salud > 0 && (equipo === 1 || equipo === 2), color: !(salud > 0) ? '#969187' : equipo === 1 ? '#ff5640' : tipo === 'J' && sinClase ? '#6eff82' : '#5aafff' })).filter(p => p.equipo === 1 || p.equipo === 2);
      this.contar();
    }
    contar() {
      const s = this.s, q = this.puntos.find(p => p.num === this.sigue);
      this.aviso.textContent = s.sinMapa || this.fallo || (!this.zona ? T('Cargando el plano...') : q ? T('Siguiendo a {0}', q.nombre || s.otros) : !this.recibido ? T('Esperando posiciones...') : this.puntos.some(p => p.persona) ? T('Toca a un jugador para seguirlo.') : T('Todavía no hay nadie.'));
    }
    /** Entre una posición y la siguiente el punto se desliza en lugar de saltar. */
    situados() {
      const f = Math.min((performance.now() - this.llego) / 220, 1);
      return this.puntos.filter(p => this.otros || p.persona).map(p => { const a = this.antes.find(q => q.num === p.num && q.tipo === p.tipo); if (!a || Math.abs(a.x - p.x) + Math.abs(a.y - p.y) > 500) return p; const g = ((p.giro - a.giro) % 360 + 540) % 360 - 180; return { ...p, x: a.x + (p.x - a.x) * f, y: a.y + (p.y - a.y) * f, giro: a.giro + g * f }; });
    }
    async plano(techo) {
      const clave = this.s.mapa + '/' + techo; if (clave === this.pedido || this.cargando) return; this.cargando = true; this.pedido = clave;
      try {
        const r = await pedir(`servidores/${this.s.id}/plano${techo == null ? '' : '?techo=' + techo}`), foto = await createImageBitmap(await r.blob()), otro = this.mapa !== r.headers.get('X-Mapa');
        this.zona = r.headers.get('X-Zona').split(',').map(Number); this.mapa = r.headers.get('X-Mapa'); this.foto = foto; this.fallo = ''; if (otro || !this.escala) this.verTodo();
      } catch (x) { this.fallo = x.message; this.foto = null; setTimeout(() => this.pedido = '', 5000); }
      this.cargando = false; this.contar();
    }
    dibujar() {
      const c = this.lienzo, d = devicePixelRatio || 1, { w, h } = this; if (!w) return; if (c.width !== Math.round(w * d) || c.height !== Math.round(h * d)) { c.width = Math.round(w * d); c.height = Math.round(h * d); if (this.zona && this.escala <= this.minima) this.verTodo(); }
      const g = c.getContext('2d'); g.setTransform(d, 0, 0, d, 0, 0); g.fillStyle = '#0e0d0c'; g.fillRect(0, 0, w, h);
      const v = this.situados(), q = v.find(p => p.num === this.sigue), guia = q ?? v.find(p => p.persona && p.vivo), nivel = this.porPiso && guia ? guia.z : null;
      this.plano(nivel == null ? null : Math.round((nivel + 60) / 48) * 48); if (!this.foto) return;
      if (q) { this.cx = q.x; this.cy = q.y; }
      const z = this.zona, [x0, y0] = this.en(z[0], z[3]); g.imageSmoothingQuality = 'high'; g.drawImage(this.foto, x0, y0, (z[2] - z[0]) * this.escala, (z[3] - z[1]) * this.escala);
      for (const p of v.sort((a, b) => (a.persona - b.persona) || (a.vivo - b.vivo))) {
        const [x, y] = this.en(p.x, p.y), r = p.persona ? 7 : 4.5; if (x < -30 || y < -30 || x > w + 30 || y > h + 30) continue;
        g.globalAlpha = nivel != null && Math.abs(p.z - nivel) > 130 ? .4 : 1;      // quien está en otro piso se ve apagado
        if (!p.vivo) { g.strokeStyle = '#969187'; g.lineWidth = 2; g.beginPath(); g.moveTo(x - 4, y - 4); g.lineTo(x + 4, y + 4); g.moveTo(x + 4, y - 4); g.lineTo(x - 4, y + 4); g.stroke(); continue; }
        const halo = g.createRadialGradient(x, y, 0, x, y, r * 3); halo.addColorStop(0, p.color + 'b0'); halo.addColorStop(1, p.color + '00'); g.fillStyle = halo; g.beginPath(); g.arc(x, y, r * 3, 0, 7); g.fill();
        const a = p.giro * Math.PI / 180, vx = Math.cos(a), vy = -Math.sin(a); g.fillStyle = p.color; g.strokeStyle = '#0a0908'; g.lineWidth = 1.2;
        g.beginPath(); g.moveTo(x + vx * (r + 8), y + vy * (r + 8)); g.lineTo(x + vx * r * .4 - vy * r * .95, y + vy * r * .4 + vx * r * .95); g.lineTo(x + vx * r * .4 + vy * r * .95, y + vy * r * .4 - vx * r * .95); g.closePath(); g.fill(); g.stroke();
        if (p.num === this.sigue) { g.strokeStyle = '#fff'; g.lineWidth = 2; } g.beginPath(); g.arc(x, y, r, 0, 7); g.fill(); g.stroke();
      }
      g.globalAlpha = 1; if (this.nombres) { g.font = '600 13px system-ui'; g.textAlign = 'center'; for (const p of v) if (p.persona) { const [x, y] = this.en(p.x, p.y), a = g.measureText(p.nombre).width; g.fillStyle = '#000b'; g.fillRect(x - a / 2 - 5, y - 32, a + 10, 18); g.fillStyle = '#eae3d2'; g.fillText(p.nombre, x, y - 18); } }
    }
  }

  // ---------- páginas ----------

  /** Solo se rehace lo que cambió: así no se pierde un toque ni el sitio donde se estaba leyendo. */
  const pintado = new WeakMap(), poner = (n, clave, f) => { clave = JSON.stringify(clave); if (pintado.get(n) === clave) return; pintado.set(n, clave); n.replaceChildren(...f().filter(x => x != null)); };
  let partes = {};

  function pintar() {
    if (!yo) return; const s = servidores.find(x => x.id === viendo);
    if (viendo && !s && servidores.length) { ir('servidores'); return; }
    if (pagina === 'servidores') poner(partes.lista, servidores, () => [...servidores].sort((a, b) => (b.estado !== 'apagado') - (a.estado !== 'apagado')).map(s => e('button.tarjeta' + (s.estado === 'encendido' ? '.viva' : ''), { type: 'button', onclick: () => ir('servidor', s.id) },
      e('span.fila', {}, e('span.luz.' + s.estado), e('b', {}, s.nombre), e('span.suave', {}, estado(s))), e('small', {}, s.juego + '  ·  ' + s.nombreMapa), s.estado === 'encendido' ? e('small.verde', {}, T('{0} de {1} jugadores', s.jugadores.length, s.cupo) + (personas(s) ? '  ·  ' + s.jugadores.filter(j => !j.bot).slice(0, 6).map(j => j.nombre).join(', ') : '')) : null)));
    if (pagina !== 'servidor' || !s) return;
    const on = s.estado === 'encendido', quieto = s.ocupado || s.estado === 'iniciando' || s.estado === 'deteniendo';
    poner(partes.cima, [s.nombre, s.estado, s.juego, s.nombreMapa, s.mapa], () => [e('div.cima', {}, e('h2', {}, s.nombre)), e('div.fila', {}, e('span.luz.' + s.estado), e('span', {}, estado(s)), e('span')), e('p.suave', {}, `${s.juego}  ·  ${s.nombreMapa} (${s.mapa})`)]);
    poner(partes.acciones, [s.estado, quieto, s.mapa, s.jugadores.length], () => !yo.operador ? [e('p.suave', {}, T('Este teléfono solo puede mirar.'))] : [
      on ? placa(T('Detener'), () => detener(s), '.rojo') : placa(T('Encender'), () => hacer(s, 'encender'), '.laton'), placa(T('Reiniciar'), () => reiniciar(s)), placa(T('Cambiar de mapa'), () => elegirMapa(s))].map((b, i) => (b.disabled = quieto || i === 1 && !on, b)));
    partes.cifras.hidden = !on; if (on) poner(partes.cifras, [s.cpu, s.memoria, s.puerto, rato(s.desde), idioma], () => [[rato(s.desde), 'Encendido'], [s.cpu + ' %', 'Procesador'], [s.memoria + ' MB', 'Memoria'], [s.puerto, 'Puerto']].map(([v, t]) => e('div', {}, v, e('span', {}, T(t)))));
    poner(partes.gente, [s.jugadores, on, s.cupo], () => [e('h3', {}, on ? T('{0} de {1} jugadores', s.jugadores.length, s.cupo) : T('Jugadores')), s.jugadores.length ? e('div.lista', {}, ...s.jugadores.map(j => e('div.fila', {}, e('div', {}, e('b', {}, j.nombre), e('small', {}, j.bot ? T('Bot') : T('Ping {0}  ·  {1} puntos', j.ping, j.puntos))), yo.operador ? placa(T('Expulsar'), () => expulsar(s, j), '.corta') : e('span')))) : e('p.suave', {}, on ? T('Todavía no hay nadie.') : T('Apagado'))]);
    if (radar) { radar.s = s; radar.contar(); if (!on) radar.puntos = []; }
  }

  function escuchar(mapa = '') {
    fuente?.close(); const f = fuente = new EventSource('/v1/eventos' + (mapa ? '?mapa=' + mapa : '')), red = $('red');
    f.onopen = () => { red.textContent = yo?.pc ?? ''; red.className = ''; };
    f.addEventListener('estado', x => { servidores = JSON.parse(x.data); pintar(); });
    f.addEventListener('vivo', x => radar?.llega(JSON.parse(x.data)));
    f.onerror = async () => { if (f !== fuente) return; red.textContent = T('Sin conexión con el PC. Lo vuelvo a intentar...'); red.className = 'mal'; if (f.readyState === 2) { f.close(); setTimeout(() => { if (f === fuente) pedir('yo').then(() => escuchar(viendo && radar ? viendo : ''), () => yo && f === fuente && f.onerror()); }, 3000); } };
  }

  function ir(a, id = '') {
    radar && (radar.vivo = false); radar = null; clearInterval(cerrarRegistro); const antes = viendo; pagina = a; viendo = id; partes = {}; const m = $('pagina'); scrollTo(0, 0);
    if (history.state?.a !== a || history.state?.id !== id) history[history.state ? 'pushState' : 'replaceState']({ a, id }, '', '/');
    for (const b of $('pie').children) { const aqui = b.dataset.a === a || b.dataset.a === 'servidores' && a === 'servidor'; if (aqui) b.setAttribute('aria-current', 'page'); else b.removeAttribute('aria-current'); }
    if (a === 'servidores') { m.replaceChildren(partes.lista = e('div')); if (antes) escuchar(); }
    else if (a === 'servidor') {
      const s = servidores.find(x => x.id === id); if (!s) return ir('servidores'); const lienzo = e('canvas', { 'aria-label': T('Mapa en vivo') }), aviso = e('p', { role: 'status' });
      const llave = (t, k) => { const b = placa(T(t), () => { radar[k] = !radar[k]; b.setAttribute('aria-pressed', radar[k]); }, '.corta'); return b; }; const llaves = [llave('Por pisos', 'porPiso'), llave('Nombres', 'nombres'), llave('otros', 'otros')]; llaves[2].textContent = s.otros;
      m.replaceChildren(placa('‹ ' + T('Servidores'), () => ir('servidores'), '.corta'), e('br'), e('br'), partes.cima = e('section'), partes.acciones = e('div.acciones'), partes.cifras = e('div.cifras'), partes.gente = e('section'),
        e('h3', {}, T('Mapa en vivo')), e('div.radar', {}, lienzo, aviso), e('div.mandos', {}, ...llaves, placa(T('Ver todo'), () => { radar.verTodo(); radar.contar(); }, '.corta')), e('ul.leyenda', {}, ...s.leyenda.map(l => { const i = e('i'); i.style.background = l.color; return e('li', {}, i, l.texto); })));
      radar = new Radar(lienzo, aviso, s); ['porPiso', 'nombres', 'otros'].forEach((k, i) => llaves[i].setAttribute('aria-pressed', radar[k])); escuchar(id);
      if (yo.operador) {
        const caja = e('pre.registro', { tabIndex: 0, 'aria-label': T('Registro') }); m.append(e('h3', {}, T('Registro')), caja);
        const leer = async () => { if (document.hidden) return; try { const v = await pedir(`servidores/${id}/registro`), abajo = caja.scrollTop + caja.clientHeight >= caja.scrollHeight - 20; poner(caja, v, () => v.length ? v.map(l => e('span' + (l.mal ? '.mal' : l.panel ? '.panel' : ''), {}, l.texto + '\n')) : [T('El registro está vacío.')]); if (abajo) caja.scrollTop = caja.scrollHeight; } catch { } };
        leer(); cerrarRegistro = setInterval(leer, 3000);
      }
    }
    else actividad(m);
    pintar();
  }

  async function actividad(m) {
    const lista = e('ul.sucesos.lista'); m.replaceChildren(e('h2', {}, T('Actividad')), e('br'), lista, e('h3', {}, T('Conectado a {0}  ·  Panel RTCW {1}', yo.pc, yo.version)), e('div.acciones', {}, placa(T('Desconectar este teléfono'), async () => {
      if (!await preguntar(T('¿Desconectar este teléfono? Para volver a entrar hará falta un código nuevo.'), T('Desconectar'), '.rojo')) return; try { await pedir('salir', {}); } catch (x) { return decir(x.message, true); } yo = null; entrada();
    })));
    let v; try { v = await pedir('actividad'); } catch (x) { return decir(x.message, true); }
    const que = s => ({ encender: T('Encendido'), detener: T('Apagado'), reiniciar: T('Reiniciado'), relanzar: T('Vuelto a abrir'), mapa: T('Mapa: {0}', s.detalle), orden: T('Orden: {0}', s.detalle), caida: T('Se cayó'), copia: T('Copia de seguridad'), aviso: T('No llegó un aviso'), expulsar: T('Expulsó a {0}', s.detalle), emparejar: T('Teléfono conectado') }[s.que] ?? s.que);
    const quien = q => q.startsWith('web:') ? T('desde {0}', q.slice(4)) : ({ ventana: T('desde el panel'), tarea: T('por una tarea'), bandeja: T('desde el icono junto al reloj'), windows: T('al apagarse el PC') }[q] ?? T('el panel solo'));
    lista.replaceChildren(...v.map(s => e('li' + (s.bien ? '' : '.mal'), {}, e('b', {}, [s.servidor, que(s)].filter(x => x).join('  ·  ') + (s.bien || s.que === 'caida' || s.que === 'aviso' ? '' : '  ·  ' + T('falló'))), e('small', {}, new Date(s.hora).toLocaleString(idioma, { dateStyle: 'medium', timeStyle: 'short' }) + '  ·  ' + quien(s.quien)))));
    if (!v.length) lista.append(e('li.suave', {}, T('Todavía no ha pasado nada.')));
  }

  // ---------- entrar ----------

  /** El QR trae el código detrás de una almohadilla: esa parte de la dirección nunca se envía por la red. */
  function entrada(codigo = '') {
    fuente?.close(); fuente = null; radar && (radar.vivo = false); radar = null; clearInterval(cerrarRegistro); servidores = []; $('pie').hidden = true; $('red').textContent = ''; $('caja').open && $('caja').close();
    const cod = e('input', { id: 'codigo', value: codigo, maxLength: 9, autocomplete: 'off', autocapitalize: 'characters', spellcheck: false, required: true }), nom = e('input', { value: '', placeholder: T('Mi teléfono'), maxLength: 30, autocomplete: 'off' }), b = e('button.placa.laton', { type: 'submit' }, T('Conectar'));
    const f = e('form', { onsubmit: async x => { x.preventDefault(); b.disabled = true; try { await pedir('emparejar', { codigo: cod.value, nombre: nom.value.trim() || T('Mi teléfono') }); await empezar(); } catch (y) { decir(y.message, true); } b.disabled = false; } }, e('label', {}, e('span', {}, T('Código')), cod), e('label', {}, e('span', {}, T('Nombre de este teléfono')), nom), b);
    $('pagina').replaceChildren(e('section.entrada', {}, e('img', { src: '/lobo.png', alt: '' }), e('h2', {}, T('Conectar este teléfono')), e('p.suave', {}, T('En el panel del PC abre "Móvil", crea un código y escríbelo aquí.')), f));
  }

  async function empezar() {
    yo = await pedir('yo'); $('pie').hidden = false; $('pie').replaceChildren(...[['servidores', 'Servidores'], ['actividad', 'Actividad']].map(([a, t]) => e('button', { type: 'button', 'data-a': a, onclick: () => ir(a) }, T(t)))); escuchar(); ir('servidores');
  }
  async function abrir() {
    const c = location.hash.slice(1); if (c) history.replaceState(null, '', '/');
    try { const t = await pedir('textos'); textos = t.textos; idioma = document.documentElement.lang = t.idioma; }
    catch (x) { $('pagina').replaceChildren(e('section.entrada', {}, e('p', {}, x.message), placa(T('Reintentar'), () => location.reload(), '.laton'))); return; }
    if (c) return entrada(c); try { await empezar(); } catch { if (!yo) entrada(); }
  }
  // Un código nuevo en la dirección también cuenta como moverse: de eso se ocupa el siguiente.
  addEventListener('popstate', x => { if (!yo || location.hash) return; $('caja').open && $('caja').close(); ir(x.state?.a ?? 'servidores', x.state?.id ?? ''); });
  addEventListener('hashchange', () => { if (location.hash) { yo = null; abrir(); } });
  // Con la pantalla apagada no se pide nada; al volver, se pone al día.
  document.addEventListener('visibilitychange', () => { if (!yo) return; if (document.hidden) { fuente?.close(); fuente = null; } else escuchar(radar ? viendo : ''); });
  abrir();
}
