(() => {
    const root = document.documentElement;
    const all = (selector, scope = document) => Array.from(scope.querySelectorAll(selector));
    const themeKey = "civic-lens-theme";

    const measureSegmented = group => {
        const selected = group.querySelector("[aria-pressed='true'], [aria-current='true']");
        let thumb = group.querySelector(".segmented-thumb");
        if (!selected || selected.offsetParent === null) return;
        if (!thumb) {
            thumb = document.createElement("span");
            thumb.className = "segmented-thumb";
            group.prepend(thumb);
        }
        thumb.style.width = `${selected.offsetWidth}px`;
        thumb.style.height = `${selected.offsetHeight}px`;
        thumb.style.transform = `translate(${selected.offsetLeft - 2}px, ${selected.offsetTop - 2}px)`;
        group.classList.add("is-measured");
    };
    let measurePending = false;
    const measureAll = () => {
        if (measurePending) return;
        measurePending = true;
        requestAnimationFrame(() => {
            measurePending = false;
            all(".segmented").forEach(measureSegmented);
        });
    };

    const showTheme = choice => all("[data-theme-choice]").forEach(button =>
        button.setAttribute("aria-pressed", String(button.dataset.themeChoice === choice)));
    const setTheme = choice => {
        if (choice) root.dataset.theme = choice;
        else delete root.dataset.theme;
        try {
            if (choice) localStorage.setItem(themeKey, choice);
            else localStorage.removeItem(themeKey);
        } catch {}
        showTheme(choice);
    };

    const setLinked = (key, linked) => all(`[data-link="${CSS.escape(key)}"]`).forEach(element => {
        if (element.offsetParent !== null) element.classList.toggle("is-linked", linked);
    });

    const setLayout = (view, choice) => {
        view.dataset.layout = choice;
        all("[data-layout-choice]", view).forEach(button =>
            button.setAttribute("aria-pressed", String(button.dataset.layoutChoice === choice)));
    };

    const showMissingPortrait = image => {
        const portrait = image.closest("[data-portrait]");
        const fallback = portrait?.querySelector("template[data-portrait-fallback]");
        if (fallback) portrait.replaceChildren(fallback.content.cloneNode(true));
    };

    document.addEventListener("error", event => {
        const image = event.target;
        if (image instanceof HTMLImageElement && image.matches("[data-portrait-image]")) showMissingPortrait(image);
    }, true);

    const init = () => {
        all(".theme-toggle, .theme-menu").forEach(toggle => { toggle.hidden = false; });
        all("[data-layout-switch]").forEach(control => { control.hidden = false; });
        all("[data-portrait-image]").filter(image => image.complete && image.naturalWidth === 0).forEach(showMissingPortrait);
        showTheme(root.dataset.theme || "");
    };

    document.addEventListener("click", event => {
        const target = event.target instanceof Element ? event.target : null;
        const theme = target?.closest("[data-theme-choice]");
        if (theme) { setTheme(theme.dataset.themeChoice); return; }
        const layout = target?.closest("[data-layout-choice]");
        if (layout) {
            const view = layout.closest("[data-layout]");
            setLayout(view, layout.dataset.layoutChoice);
        }
    });
    for (const [type, linked] of [["mouseover", true], ["focusin", true], ["mouseout", false], ["focusout", false]]) {
        document.addEventListener(type, event => {
            const element = event.target instanceof Element ? event.target.closest("[data-link]") : null;
            if (element) setLinked(element.dataset.link, linked);
        });
    }
    // Only the review workspace draws a moving selection behind its buttons.
    if (!document.body.classList.contains("public")) {
        window.addEventListener("resize", measureAll);
        document.fonts?.ready.then(measureAll);
        new MutationObserver(measureAll)
            .observe(document.body, { subtree: true, childList: true, attributes: true, attributeFilter: ["aria-pressed", "aria-current"] });
        measureAll();
    }

    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", init);
    else init();
})();
