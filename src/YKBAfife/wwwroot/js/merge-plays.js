(() => {
    const panel = document.getElementById("play-merge-panel");
    if (!panel) return;

    const form = panel.querySelector("form");
    const submit = form.querySelector("[type=submit]");
    const closeButton = panel.querySelector("[data-merge-close]");
    const backdrop = document.querySelector("[data-merge-backdrop]");
    const plays = JSON.parse(panel.querySelector("[data-merge-options]").textContent);
    const byId = new Map(plays.map(play => [play.id, play]));
    const selectedPlay = side => byId.get(form.elements.namedItem(side + "PlayId").value);
    const nameKey = name => name.trim().toLocaleLowerCase("tr-TR");
    let opener;
    let submitting = false;

    const setOptions = (input, options, value, disabled) => {
        input.closest("[data-lazy-search-select]").dispatchEvent(new CustomEvent("lazy-select:options", {
            detail: { options, value, disabled }
        }));
    };

    const resetSelections = () => {
        for (const section of form.querySelectorAll("[data-merge-side]")) {
            section.dispatchEvent(new Event("merge:reset"));
        }
        submit.disabled = true;
    };

    for (const section of form.querySelectorAll("[data-merge-side]")) {
        const side = section.dataset.mergeSide;
        const name = section.querySelector("#" + side + "-play-name");
        const theater = section.querySelector("#" + side + "-theater");
        const groups = new Map();
        for (const play of plays.filter(play => play.recordType === (side === "source"))) {
            const key = nameKey(play.playName);
            if (!groups.has(key)) groups.set(key, []);
            groups.get(key).push(play);
        }
        const names = Array.from(groups, ([value, rows]) => ({ value, text: rows[0].playName }));
        section.addEventListener("merge:reset", () => {
            setOptions(name, names, "", false);
            setOptions(theater, [], "", true);
        });
        name.addEventListener("change", () => {
            const matches = groups.get(name.value) ?? [];
            const options = matches.map(play => ({
                value: play.id,
                text: matches.some(other => other.id !== play.id && nameKey(other.theaterName) === nameKey(play.theaterName))
                    ? play.theaterName + " (" + play.id + ")" : play.theaterName
            }));
            setOptions(theater, options, matches.length === 1 ? matches[0].id : "", matches.length <= 1);
        });
        section.addEventListener("change", () => {
            submit.disabled = !selectedPlay("source") || !selectedPlay("target");
        });
    }

    const close = () => {
        panel.classList.remove("is-open");
        panel.inert = true;
        panel.setAttribute("aria-hidden", "true");
        backdrop.classList.remove("is-open");
        backdrop.hidden = true;
        document.body.classList.remove("play-filter-open");
        opener?.setAttribute("aria-expanded", "false");
        opener?.focus();
    };
    document.addEventListener("click", event => {
        const trigger = event.target.closest('[data-complex-table-panel-target="play-merge-panel"]');
        if (!trigger) return;
        opener = trigger;
        resetSelections();
        panel.inert = false;
        panel.setAttribute("aria-hidden", "false");
        trigger.setAttribute("aria-expanded", "true");
        backdrop.hidden = false;
        backdrop.classList.add("is-open");
        panel.classList.add("is-open");
        document.body.classList.add("play-filter-open");
        closeButton.focus();
    });
    closeButton.addEventListener("click", close);
    backdrop.addEventListener("click", close);
    panel.addEventListener("keydown", event => {
        if (event.key === "Escape") {
            if (event.target.closest("[data-lazy-select-panel]")) return;
            const openSelect = panel.querySelector(".lazy-search-select.is-open [data-lazy-select-trigger]");
            if (openSelect) openSelect.click();
            else close();
        }
        if (event.key === "Tab") {
            const buttons = [...panel.querySelectorAll("button:enabled, input[type=search]")].filter(el => el.getClientRects().length);
            const boundary = event.shiftKey ? buttons[0] : buttons.at(-1);
            if (event.target === boundary) {
                event.preventDefault();
                (event.shiftKey ? buttons.at(-1) : buttons[0]).focus();
            }
        }
    });
    form.addEventListener("submit", event => {
        event.preventDefault();
        const source = selectedPlay("source");
        const target = selectedPlay("target");
        if (!source || !target || submitting) return;

        const label = play => {
            const strong = document.createElement("strong");
            strong.textContent = play.theaterName + " / " + play.playName;
            return strong;
        };
        const message = document.createDocumentFragment();
        message.append(label(source), " adlı Admin Girişli oyunun verilerini,\n ", label(target),
            " adlı Künye Girişli oyuna aktarmak istediğinize emin misiniz?*");
        const note = document.createElement("small");
        note.className = "play-merge-confirm-note";
        note.textContent = "*Bu işlem sonrasında Admin Girişli oyun, tüm verileriyle birlikte sistemden silinecektir.";
        message.append(note);
        window.genericPopup.show({
            type: "question", messageContent: message, confirmText: "Evet", cancelText: "İptal",
            showCancel: true, returnFocus: submit,
            onConfirm: () => {
                if (submitting) return;
                submitting = true;
                submit.disabled = true;
                form.submit();
            }
        });
    });
})();
