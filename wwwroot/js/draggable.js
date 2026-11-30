let offsetX, offsetY;

document.querySelectorAll(".draggable").forEach(element => {
    element.addEventListener('pointerdown', PointerDown);
    element.addEventListener('pointermove', PointerMove);
    element.addEventListener('pointerup', PointerUp);
    element.addEventListener('dblclick', DragReset);
});

document.querySelectorAll(".drag-disable").forEach(element => {
    element.draggable = true;

    element.ondragstart = DragCancel;
    element.ondragend = DragCancel;
});

function PointerDown(event) {
    if ((event.target != event.currentTarget && !event.target.closest(".drag-through")) || event.target.classList.contains("drag-disable"))
        return;

    //if (event.target.closest("input, form, button, dialog, span, img, select, textarea, a, [drag-disable]"))
    //    return;

    let rect = event.currentTarget.getBoundingClientRect();

    offsetX = event.clientX - rect.left;
    offsetY = event.clientY - rect.top;

    event.currentTarget.style.position = "absolute";
    event.currentTarget.style.left = `${event.clientX - offsetX}px`;
    event.currentTarget.style.top = `${event.clientY - offsetY}px`;

    event.currentTarget.setPointerCapture(event.pointerId);

    //event.target.style.position = "absolute";
    //event.target.style.opacity = '0.4';
    //
    //event.target.style.cursor = 'grab';

    return false;
}

function PointerMove(event) {
    if (!event.target.hasPointerCapture(event.pointerId))
        return;

    event.currentTarget.style.left = `${event.clientX - offsetX}px`;
    event.currentTarget.style.top = `${event.clientY - offsetY}px`;
}

function PointerUp(event) {
    if (event.currentTarget.hasPointerCapture(event.pointerId))
        event.currentTarget.releasePointerCapture(event.pointerId);
}

function DragReset(event) {
    if (event.currentTarget.classList.contains('nodblclick'))
        return;

    event.currentTarget.style.position = "";
    event.currentTarget.style.left = "";
    event.currentTarget.style.top = "";
}

function DragCancel(event) {
    event.preventDefault();
    event.stopPropagation();
}