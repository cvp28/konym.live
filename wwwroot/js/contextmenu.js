let ContextX, ContextY;

$id("root").addEventListener("contextmenu", function (event) {
    event.preventDefault();

    ContextX = event.pageX;
    ContextY = event.pageY;

    let menu = $id("context-menu");

    menu.removeAttribute("hidden");
    menu.style.left = ContextX + "px";
    menu.style.top = ContextY + "px";

    document.addEventListener("click", function() {
        menu.setAttribute("hidden", "");
    },
    { once: true });
});

function Toggle(element) {
    element.toggleAttribute("hidden");
    element.style.left = ContextX + "px";
    element.style.top = ContextY + "px";
}