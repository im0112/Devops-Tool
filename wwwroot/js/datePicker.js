// Positions the SimpleDatePicker popup in fixed, viewport-relative coordinates
// computed from its field's actual on-screen position. Flips above the field
// when there isn't room below, and clamps horizontally so it never extends
// past the left/right edge of the window. Re-evaluates on scroll/resize so it
// stays correct as the window is resized or the page scrolls.
window.workReportToolDatePicker = (function () {
    const instances = new Map();
    const GAP = 4;

    function computePosition(fieldEl, popupEl) {
        const fieldRect = fieldEl.getBoundingClientRect();
        const popupWidth = popupEl.offsetWidth;
        const popupHeight = popupEl.offsetHeight;
        const viewportWidth = document.documentElement.clientWidth;
        const viewportHeight = document.documentElement.clientHeight;

        const spaceBelow = viewportHeight - fieldRect.bottom;
        const spaceAbove = fieldRect.top;
        const openUpward = spaceBelow < popupHeight && spaceAbove > spaceBelow;

        popupEl.style.top = openUpward
            ? `${Math.max(GAP, fieldRect.top - popupHeight - GAP)}px`
            : `${fieldRect.bottom + GAP}px`;

        // Anchor the popup's right edge to the field's right edge by default;
        // if that would push it past the left edge of the window, anchor the
        // left edge to the field's left edge instead.
        const rightAligned = fieldRect.right - popupWidth;
        const left = rightAligned < GAP ? fieldRect.left : rightAligned;
        popupEl.style.left = `${Math.max(GAP, Math.min(left, viewportWidth - popupWidth - GAP))}px`;
    }

    return {
        attach: function (fieldEl, popupEl) {
            const onReposition = () => computePosition(fieldEl, popupEl);
            onReposition();
            window.addEventListener('scroll', onReposition, true);
            window.addEventListener('resize', onReposition);

            const id = crypto.randomUUID();
            instances.set(id, { onReposition });
            return id;
        },
        reposition: function (id) {
            const instance = instances.get(id);
            if (instance) {
                instance.onReposition();
            }
        },
        detach: function (id) {
            const instance = instances.get(id);
            if (instance) {
                window.removeEventListener('scroll', instance.onReposition, true);
                window.removeEventListener('resize', instance.onReposition);
                instances.delete(id);
            }
        }
    };
})();
