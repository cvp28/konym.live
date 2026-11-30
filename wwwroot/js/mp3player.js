const audio = new Audio();

// Just a list of paths with filenames for songs the user wants to hear in sequence.
let playlist = [];

let refresh_modal = true;
let folder;
let filename;

ClearDiscordActivity();
InitMediaSession();

audio.volume = $id("volume-slider").value;

audio.onloadedmetadata = function () {
	$id("seek-slider").max = audio.duration;
};

// update seek bar
audio.ontimeupdate = function () {
	$id("seek-slider").value = audio.currentTime;
};

audio.onplaying = function () {
	// This may trigger many many times but it will at least guarantee that the activity is reset on loop
	SetDiscordActivity();
};

audio.onended = function () {
	ClearDiscordActivity();

	$id("seek-slider").value = 0;
	audio.currentTime = 0;
};

$id("media-player").addEventListener("click", OnMp3Input);
$id("media-player").addEventListener("input", OnMp3Input);
$id("mp-list-modal").addEventListener("click", OnModalInput);

function OnMp3Input(event) {
	switch (event.target.dataset?.action) {
		case "play":
			PlayPause();
			break;

		case "random":
			PlayRandomMp3();
			break;

		case "list":
			ShowList();
			break;

		case "loop":
			ToggleApplied(event.target);
			break;

		case "stop":
			audio.pause();
			audio.src = "";
			audio.load();
			SetMarquee("Select a track!");
			break;

		case "volume":
			audio.volume = $id("volume-slider").value;
			break;

		case "seek":
			audio.currentTime = $id("seek-slider").value;
			break;
	}
}

function OnModalInput(event) {
	const modal = $id("mp-list-modal");
	const dialogDimensions = modal.getBoundingClientRect();

	if (
		event.clientX < dialogDimensions.left ||
		event.clientX > dialogDimensions.right ||
		event.clientY < dialogDimensions.top ||
		event.clientY > dialogDimensions.bottom
	) {
		modal.close();
		return;
	}

	console.log(event.target);

	switch (event.target.dataset?.action) {
		case "list-play":
			ResetAndPlayMp3(event.target.getAttribute('data-path') + "\\" + event.target.innerHTML);
			break;

		case "list-pl-update":
			UpdatePlaylistSelection(event);
			break;

		case "refresh-list":
			modal.dispatchEvent(new Event('mp-list-show-event'))
			break;
	}
}

function PlayPause() {
	if (audio.paused) {
		audio.play();
	}
	else {
		audio.pause();
	}
}

async function PlayRandomMp3() {
	const response = await fetch("/frag/random-song");

	if (!response.ok)
		throw new Error("Failed to fetch random song via /frag/random-song");

	const path = await response.text();
	ResetAndPlayMp3(path);
}

function ShowList() {
	let modal = $id("mp-list-modal");

	modal.showModal();

	if (refresh_modal) {
		modal.dispatchEvent(new Event("mp-list-show-event"))
		refresh_modal = false;
	}
}

function ToggleApplied(elem) {
	elem.classList.toggle("applied");
	audio.loop = elem.classList.contains("applied");
}

function ResetAndPlayMp3(path) {
	// adding date.now to force the browser to always fetch the file from the origin server
	audio.src = `${path}?t=${Date.now()}`;
	audio.play();

	let elems = path.split("\\");

	filename = elems.pop();
	folder = elems.join('\\');

	SetMediaMetadata(filename);
	SetMarquee(filename);
	SetDiscordActivity();
}

function SetMarquee(text) {
	let marquee = $id("media-name");

	marquee.innerHTML = text;
	marquee.style.animation = "none";
	marquee.offsetHeight;
	marquee.style.animation = "marquee 15s linear infinite";
}

function UpdatePlaylistSelection(event) {
	const elem = event.target;

	const type = elem.dataset.type;

	if (type === "folder") {
		let cbs = elem.parentElement.parentElement.querySelectorAll("#mp3-pl-checkbox");

		for (let cb of cbs)
			cb.checked = elem.checked;
	}
	else if (type === "file") {
		let cbs = elem.parentElement.parentElement.querySelectorAll("#mp3-pl-checkbox");

		let check = true;

		for (let cb of cbs)
			check &= cb.checked;

		elem.parentElement.parentElement.parentElement.querySelector("#mp3-pl-checkbox").checked = check;
	}
}

function InitMediaSession() {
	if (!("mediaSession" in navigator)) return;

	let ms = navigator.mediaSession;

	ms.setActionHandler('play', () => audio.play());
	ms.setActionHandler('pause', () => audio.pause());
	ms.setActionHandler("nexttrack", () => PlayRandomMp3());
	ms.setActionHandler("previoustrack", null);

	ms.setActionHandler('seekbackward', (details) => {
		// Fall back to a default value if no specific offset time is provided
		const offset = details.seekOffset || 10;
		audio.currentTime = Math.max(audio.currentTime - offset, 0);
	});

	ms.setActionHandler('seekforward', (details) => {
		const offset = details.seekOffset || 10;
		audio.currentTime = Math.min(audio.currentTime + offset, audio.duration);
	});

	audio.addEventListener('play', () => {
		ms.playbackState = 'playing';
		SetDiscordActivity();
	});

	audio.addEventListener('pause', () => {
		ms.playbackState = 'paused';
		ClearDiscordActivity();
	});

	audio.addEventListener('timeupdate', UpdatePositionState);
	audio.addEventListener('ratechange', UpdatePositionState);
	audio.addEventListener('durationchange', UpdatePositionState);
}

function UpdatePositionState() {
	if ('setPositionState' in navigator.mediaSession) {
		navigator.mediaSession.setPositionState({
			duration: audio.duration || 0,
			playbackRate: audio.playbackRate,
			position: audio.currentTime
		});
	}
}

function SetMediaMetadata(filename) {
	navigator.mediaSession.metadata = new MediaMetadata({
		title: filename
	});
}

function SetDiscordActivity() {
	const elapsedTimeMs = Math.ceil(audio.currentTime * 1000);

	window.postMessage({
		type: "SET_DISCORD_RPC",
		payload: {
			application_id: "1570619339789574244",
			name: "konym.live",
			type: 2,
			details: `▶️ ${filename}`,
			state: `📂 ${folder}`,
			timestamps: {
				start: Date.now() - elapsedTimeMs
			}
		}
	}, "*");
}

function ClearDiscordActivity() {
	window.postMessage({
		type: "SET_DISCORD_RPC",
		payload: null
	}, "*");
}