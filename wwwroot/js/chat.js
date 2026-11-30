let ws;
let fit;
let webgl;
let canvas;
let attach;
let term;

let Terminal;
let FitAddon;
let WebglAddon;
let CanvasAddon;
let AttachAddon;

const MSG_CTRL = 0x00;
const MSG_TERM = 0x01;

const encoder = new TextEncoder();
const decoder = new TextDecoder();

async function ConnectToChat() {
	SetTermVisible(true);

	$id("loading-div").style.display = "";

	await LoadXtermStyles();

	Terminal = await import("/frag/xterm-core");
	FitAddon = await import("/frag/xterm-fit-addon");
	WebglAddon = await import("/frag/xterm-webgl-addon");
	CanvasAddon = await import("/frag/xterm-canvas-addon");
	//AttachAddon = await import("/frag/xterm-attach-addon");

	$id("loading-div").style.display = "none";

	ws = new WebSocket(`wss://${location.host}/chat-ws`);
	ws.binaryType = "arraybuffer";
	
	ws.onopen = WsOpen;
	ws.onerror = WsError;
	ws.onclose = WsClose;

	// Data from server gets dispatched based on its channel
	ws.onmessage = event => {
		const view = new Uint8Array(event.data);

		if (view.length === 0) return;

		const channel = view[0];
		const payload = view.subarray(1);

		switch (channel) {
			case MSG_CTRL:
				// just log the payload for debugging atm
				console.log(JSON.parse(decoder.decode(payload)));
				break;

			case MSG_TERM:
				term.write(decoder.decode(payload));
				break;
		}
	}
}

function DisconnectFromChat() {
	ws?.close(1000, "Chat session closed");
}

async function WsOpen(event) {

	term = new Terminal.Terminal({
		cols: 120,
		rows: 30
	});

	try {
		webgl = new WebglAddon.WebglAddon();
		term.loadAddon(webgl);
	}
	catch (webgl_ex) {
		console.warn("Failed to load WebGL renderer for xterm.js:", webgl_ex);

		try {
			canvas = new CanvasAddon.CanvasAddon();
			term.loadAddon(canvas);
		}
		catch (canvas_ex) {
			console.warn("Failed to load Canvas renderer for xterm.js:", canvas_ex);
		}
	}

	fit = new FitAddon.FitAddon();
	term.loadAddon(fit);
	
	// User input comes across the term channel
	term.onData(data => {
		SendChannelFrame(ws, MSG_TERM, encoder.encode(data));
	});

	term.open($id("terminal"));

	// hide the cursor
	term.write('\x1b[?25l');
	term.focus();
}

function WsError(event) {
	SetTermVisible(false);
	ws.close(1000, "Chat websocket session error");
}

function WsClose(event) {
	SetTermVisible(false);
	Cleanup();
}

function MakeJsonPayload(obj) {
	return encoder.encode(JSON.stringify(obj));
}

function SendChannelFrame(ws, channel, payload) {
	const frame = new Uint8Array(1 + payload.length);

	frame[0] = channel;
	frame.set(payload, 1);

	ws.send(frame);
}

function LoadXtermStyles() {
	return new Promise((resolve, reject) => {
		if ($id("xterm-css")) {
			resolve()
			return;
		}

		let link = document.createElement("link");

		link.id = "xterm-css";
		link.rel = "stylesheet";
		link.href = "https://unpkg.com/@xterm/xterm/css/xterm.css";

		document.head.appendChild(link);

		link.onload = () => resolve(link);
		link.onerror = () => reject(new Error("Failed to load xterm css"));
	});
}

function UnloadXtermStyles() {
	$id("xterm-css").remove();
}

function SetTermVisible(mode) {
	$id("terminal").toggleAttribute("hidden", !mode);
	$id("connect-div").toggleAttribute("hidden", mode);
}

function Cleanup() {
	fit?.dispose();
	webgl?.dispose();
	attach?.dispose();
	term?.dispose();

	UnloadXtermStyles();

	fit = null;
	webgl = null;
	attach = null;
	term = null;

	Terminal = null;
	FitAddon = null;
	WebglAddon = null;
	CanvasAddon = null;
	AttachAddon = null;

	ws = null;
}