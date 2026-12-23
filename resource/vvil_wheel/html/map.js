// ハンコンの生の値を、運転の値(ハンドル -1〜1・ペダル 0〜1)に変える
(function (root) {
	const clamp = (v, a, b) => Math.min(b, Math.max(a, v));
	// 休みの値からいちばん動いた軸
	function moved(rest, now, skip) {
		let best = -1, size = 0.25;
		now.forEach((v, i) => {
			const d = Math.abs(v - rest[i]);
			if (!(skip || []).includes(i) && d > size) { best = i; size = d; }
		});
		return best;
	}
	function steer(v, s) {
		const left = s.left - s.center, right = s.right - s.center, d = v - s.center;
		let x = Math.sign(d) === Math.sign(right) ? d / right : -(d / left);
		x = clamp(x * s.gain, -1, 1);
		const a = Math.abs(x);
		if (a < s.dead) return 0;
		// 線の形(1=まっすぐ、大きいほど中央がゆるやか)と、ゲーム側の遊びの補正
		const y = Math.pow((a - s.dead) / (1 - s.dead), s.curve);
		return Math.sign(x) * (s.assist + (1 - s.assist) * y);
	}
	function pedal(v, p) {
		const y = clamp((v - p.rest) / (p.full - p.rest), 0, 1);
		return y < 0.04 ? 0 : (y - 0.04) / 0.96;
	}
	root.WheelMap = { moved, steer, pedal, clamp };
})(typeof window === 'undefined' ? module.exports : window);
