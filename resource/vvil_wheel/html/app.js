const $ = (id) => document.getElementById(id);
const post = (name, data) => fetch(`https://${GetParentResourceName()}/${name}`, { method: 'POST', body: JSON.stringify(data || {}) }).catch(() => {});
const ACTIONS = { handbrake: 'サイドブレーキ', horn: 'クラクション', look: '後ろを見る', camera: '視点の切り替え', lights: 'ライト', use: '[E] 決定' };
const STEPS = [
	['device', 'ハンコンをつなぎ、ハンコンのボタンをどれか1つ押してください。\nそのあと、アクセルとブレーキを1回ずつ踏んで離し、「次へ」。'],
	['rest', 'ハンドルをまっすぐにして、ペダルから足を離し、「次へ」。'],
	['left', 'ハンドルを左いっぱいに回したまま、「次へ」。'],
	['right', 'ハンドルを右いっぱいに回したまま、「次へ」。'],
	['gas', 'アクセルをいっぱいに踏んだまま、「次へ」。'],
	['brake', 'ブレーキをいっぱいに踏んだまま、「次へ」。'],
];
let s = null, draft = null, step = -1, open = false, binding = null, lastSent = '', lastTime = 0, seen = null;

const pads = () => [...navigator.getGamepads()].filter(Boolean);
const pad = () => pads().find((p) => p.id === (draft || s || {}).id) || null;

// 分かっている機種の設定（軸の番号は0から）。G29 は 2026-12-24 に実機の値で確かめた
const PRESETS = [{
	name: 'G29', match: /Product: c24f/i,
	make: (id) => ({ id, enabled: true, binds: {}, steer: { axis: 0, center: 0, left: -1, right: 1, gain: 2.5, curve: 1.2, assist: 0.2, dead: 0.05 }, gas: { axis: 2, rest: 1, full: -1 }, brake: { axis: 5, rest: 1, full: -0.4 } }),
}];
const preset = () => { for (const p of pads()) { const k = PRESETS.find((x) => x.match.test(p.id)); if (k) return { k, id: p.id }; } return null; };

// つないだ直後、まだ触っていないペダルは 0（半分踏んだ値）に見える。一度でも値が変わるまでは、踏んでいないことにする
const awake = {};
function pedalOf(p, m) {
	const v = p.axes[m.axis], key = p.id + m.axis;
	if (!awake[key]) { if (v === 0 || v === undefined) return 0; awake[key] = true; }
	return WheelMap.pedal(v, m);
}

function read(p) {
	return {
		steer: WheelMap.steer(p.axes[s.steer.axis], s.steer), gas: pedalOf(p, s.gas), brake: pedalOf(p, s.brake),
		buttons: Object.fromEntries(Object.entries(s.binds || {}).map(([k, i]) => [k, !!(p.buttons[i] && p.buttons[i].pressed)]).filter((x) => x[1])),
	};
}

function draw(extra) {
	const running = step >= 0;
	$('msg').textContent = (extra ? extra + '\n' : '') + (running ? `${step + 1}/${STEPS.length}　${STEPS[step][1]}` : s ? (pad() ? '設定済みです。ハンドルとペダルを動かすと、下の棒が動きます。' : `「${s.id}」が見つかりません。つないで、ボタンを1つ押してください。`) : 'まだ設定していません。');
	$('next').textContent = running ? '次へ' : '保存して閉じる';
	$('next').style.display = running || s ? '' : 'none';
	$('tune').style.display = !running && s ? '' : 'none';
	$('toggle').style.display = !running && s ? '' : 'none';
	if (s) {
		$('toggle').textContent = s.enabled ? 'ハンコンを使わない' : 'ハンコンを使う';
		for (const k of ['gain', 'curve', 'assist', 'dead']) { $(k).value = s.steer[k]; $(k).nextElementSibling.textContent = Number(s.steer[k]).toFixed(2); }
		$('binds').replaceChildren(...Object.entries(ACTIONS).map(([k, label]) => {
			const b = document.createElement('button');
			b.textContent = binding === k ? `${label}: ボタンを押す…` : `${label}: ${s.binds[k] === undefined ? 'なし' : s.binds[k] + 1}`;
			b.onclick = () => { binding = k; seen = null; draw(); };
			return b;
		}));
	}
}

// ゲームから見えている機器と、生の値。動かないときに、どこで止まっているかを見分けるため
let known = '';
function devices() {
	if (!open) return;
	const list = pads();
	$('devs').textContent = list.length ? '見えている機器:\n' + list.map((p) => {
		const on = p.buttons.map((b, i) => (b.pressed ? i + 1 : 0)).filter(Boolean);
		return `・${p.id}\n　軸 ${p.axes.map((v, i) => `${i + 1}:${v.toFixed(2)}`).join('  ') || 'なし'}\n　押しているボタン ${on.join(', ') || 'なし'}`;
	}).join('\n') : '見えている機器: なし（ハンコンのボタンを1つ押してください）';
	const q = step === 0 ? preset() : null;
	$('preset').style.display = q ? '' : 'none';
	if (q) $('preset').textContent = `${q.k.name} の設定をそのまま使う`;
	$('next').className = q ? '' : 'main';
	const now = list.map((p) => `${p.id} axes=${p.axes.length} buttons=${p.buttons.length} mapping=${p.mapping || '-'}`).join(' | ') || 'none';
	if (now !== known) { known = now; post('log', { text: `devices: ${now} / focus=${document.hasFocus()} visible=${document.visibilityState}` }); }
}
setInterval(devices, 150);

function restart() { draft = { binds: {} }; step = 0; binding = null; draw(); }

function next() {
	if (step < 0) return finish();
	const name = STEPS[step][0];
	if (name === 'device') {
		const p = pads().find((x) => x.buttons.some((b) => b.pressed)) || pads().find((x) => x.id === draft.id) || (pads().length === 1 ? pads()[0] : null);
		if (!p) return draw(pads().length ? '機器が複数あります。ハンコンのボタンを押しながら「次へ」を押してください。' : 'ハンコンが見つかりません。');
		if (p.axes.length < 2) return draw('この機器には、ハンドルとペダルの軸がありません。');
		draft.id = p.id;
	} else {
		const p = pad();
		if (!p) return draw('ハンコンが外れています。');
		const now = [...p.axes], st = draft.steer;
		if (name === 'rest') draft.rest = now;
		else if (name === 'left') {
			const i = WheelMap.moved(draft.rest, now);
			if (i < 0) return draw('ハンドルの動きが読めませんでした。いっぱいに回したまま押してください。');
			draft.steer = { axis: i, center: draft.rest[i], left: now[i], gain: 1.5, curve: 1.2, assist: 0.2, dead: 0.02 };
		} else if (name === 'right') {
			if ((now[st.axis] - st.center) * (st.left - st.center) >= 0 || Math.abs(now[st.axis] - st.center) < 0.25) return draw('右への動きが読めませんでした。');
			st.right = now[st.axis];
		} else {
			const used = [st.axis].concat(name === 'brake' ? [draft.gas.axis] : []);
			const i = WheelMap.moved(draft.rest, now, used);
			if (i < 0) return draw(name === 'brake' ? 'ブレーキが読めませんでした。アクセルと同じ軸になっているときは、ハンコンのソフトで「ペダルを別々にする」設定にしてください。' : 'アクセルが読めませんでした。');
			draft[name] = { axis: i, rest: draft.rest[i], full: now[i] };
		}
	}
	step++;
	if (step >= STEPS.length) { delete draft.rest; draft.enabled = true; s = draft; draft = null; step = -1; post('save', s); }
	draw();
}

function finish() { if (s) post('save', s); draft = null; step = -1; binding = null; open = false; $('box').style.display = 'none'; post('close'); }

$('next').onclick = next;
$('preset').onclick = () => {
	const q = preset();
	if (!q) return;
	s = q.k.make(q.id); draft = null; step = -1; post('save', s); draw(`${q.k.name} の設定を入れました。`);
};
$('close').onclick = finish;
$('redo').onclick = restart;
$('toggle').onclick = () => { s.enabled = !s.enabled; draw(); };
for (const k of ['gain', 'curve', 'assist', 'dead']) $(k).oninput = (e) => { s.steer[k] = Number(e.target.value); e.target.nextElementSibling.textContent = s.steer[k].toFixed(2); };
addEventListener('keydown', (e) => { if (e.key === 'Escape' && open) finish(); });

function tick() {
	requestAnimationFrame(tick);
	if (!s || step >= 0 || !(s.enabled || open)) return;
	const p = pad();
	if (!p) return;
	if (binding) {
		const down = p.buttons.map((b) => b.pressed);
		const i = seen ? down.findIndex((d, n) => d && !seen[n]) : -1;
		seen = down;
		if (i >= 0) { s.binds[binding] = i; binding = null; draw(); }
	}
	const v = read(p);
	if (open) {
		const half = Math.abs(v.steer) * 50;
		$('bSteer').style.left = (v.steer < 0 ? 50 - half : 50) + '%'; $('bSteer').style.width = half + '%';
		$('bGas').style.width = v.gas * 100 + '%'; $('bBrake').style.width = v.brake * 100 + '%';
		return;
	}
	// 変わったときだけ送る。変わらなくても0.5秒ごとに1回送って、つながっていることを知らせる
	const text = JSON.stringify({ steer: +v.steer.toFixed(3), gas: +v.gas.toFixed(3), brake: +v.brake.toFixed(3), buttons: v.buttons });
	const now = performance.now();
	if (text !== lastSent || now - lastTime > 500) { lastSent = text; lastTime = now; post('input', JSON.parse(text)); }
}

// ===== 手ごたえ: 自分のPCで動くアプリ「VVIL Wheel」につなぐ =====
let ws = null, appState = '';
function link() {
	if (!s || !s.enabled) { if (ws) ws.close(); return; }
	if (ws) return;
	let c;
	try { c = new WebSocket('ws://127.0.0.1:38765'); } catch { return; }
	ws = c;
	c.onopen = () => { appState = 'つながりました'; post('link', { on: true }); showApp(); };
	c.onmessage = (e) => { appState = String(e.data); showApp(); };
	c.onclose = () => { if (ws !== c) return; ws = null; appState = ''; post('link', { on: false }); showApp(); };
}
function showApp() { $('app').textContent = '手ごたえ（PCアプリ VVIL Wheel）: ' + (appState || 'つながっていません。アプリを使わなくても運転はできます。'); }
setInterval(link, 5000);

addEventListener('message', (e) => {
	const m = e.data || {};
	if (m.type === 'tel') { if (ws && ws.readyState === 1 && ws.bufferedAmount < 2000) ws.send(m.v); return; }
	if (m.type !== 'open' && m.type !== 'settings') return;
	s = m.settings || null;
	showApp();
	setTimeout(link, 0);
	if (s && (!s.binds || Array.isArray(s.binds))) s.binds = {};
	if (m.type === 'open') { open = true; $('box').style.display = 'block'; if (s) { step = -1; draw(); } else restart(); }
});
post('ready');
requestAnimationFrame(tick);
