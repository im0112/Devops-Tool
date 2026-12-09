// Pointer-event-based reordering, NOT the native HTML5 drag-and-drop API —
// native drag is an OS-level operation (the ghost/cursor can visually
// "escape" the window in a WebView2/Chromium host), which is exactly what
// this needs to avoid: the user wants reordering confined entirely to the
// list inside the app. Pointer events are just mouse tracking within the
// page, so there's no OS drag involved and nothing can leave the window.
//
// Animation approach: the dragged row is moved in the DOM immediately (so
// the eventual order is always correct), but visually it's kept following
// the pointer via a CSS transform, and any sibling row it passes animates
// from its old screen position to its new one (the "FLIP" technique —
// First/Last/Invert/Play) instead of snapping instantly. Without this the
// rows used to just teleport into place, which read as broken/unresponsive.
window.workReportToolDragReorder = (function () {
    const instances = new Map();
    const SETTLE_MS = 160;

    function attach(listEl, dotNetRef) {
        // Can land here with an ElementReference that hasn't resolved to a
        // real node yet — e.g. right after a reorder bumps the list's @key,
        // forcing Blazor to discard and recreate the <div>, if this runs
        // before that new element is fully wired up. Returning null (instead
        // of throwing) leaves the caller's handle unset, so it naturally
        // retries attach on the next render instead of crashing.
        if (!listEl || typeof listEl.addEventListener !== 'function') {
            return null;
        }

        let draggingRow = null;
        let grabOffsetY = 0;
        let draggingTranslateY = 0;

        function rows() {
            return Array.from(listEl.querySelectorAll(':scope > [data-drag-id]'));
        }

        function otherRows() {
            return rows().filter(r => r !== draggingRow);
        }

        function captureRects(list) {
            const map = new Map();
            for (const row of list) {
                map.set(row, row.getBoundingClientRect());
            }
            return map;
        }

        function animateToFromRects(list, beforeRects) {
            for (const row of list) {
                const oldRect = beforeRects.get(row);
                if (!oldRect) {
                    continue;
                }
                const newRect = row.getBoundingClientRect();
                const deltaY = oldRect.top - newRect.top;
                if (Math.abs(deltaY) < 0.5) {
                    continue;
                }

                row.style.transition = 'none';
                row.style.transform = `translateY(${deltaY}px)`;
                // Force layout so the browser registers the starting
                // transform before we switch it back, or it'd skip straight
                // to the end state instead of animating.
                row.getBoundingClientRect();
                requestAnimationFrame(() => {
                    row.style.transition = `transform ${SETTLE_MS}ms ease`;
                    row.style.transform = '';
                });

                row.addEventListener('transitionend', function cleanup() {
                    row.style.transition = '';
                    row.style.transform = '';
                    row.removeEventListener('transitionend', cleanup);
                });
            }
        }

        function reorderIfNeeded(desiredTop, beforeRects) {
            const height = draggingRow.getBoundingClientRect().height;
            const desiredMid = desiredTop + height / 2;

            for (const row of otherRows()) {
                const rect = beforeRects.get(row);
                const midpoint = rect.top + rect.height / 2;
                if (desiredMid < midpoint) {
                    if (row.previousElementSibling !== draggingRow) {
                        listEl.insertBefore(draggingRow, row);
                    }
                    return;
                }
            }

            if (listEl.lastElementChild !== draggingRow) {
                listEl.appendChild(draggingRow);
            }
        }

        function onPointerDown(e) {
            const handle = e.target.closest('.drag-handle');
            if (!handle) {
                return;
            }
            const row = handle.closest('[data-drag-id]');
            if (!row) {
                return;
            }

            draggingRow = row;
            grabOffsetY = e.clientY - row.getBoundingClientRect().top;
            draggingTranslateY = 0;

            row.classList.add('dragging');
            row.style.transition = 'none';
            row.setPointerCapture(e.pointerId);
            e.preventDefault();

            listEl.addEventListener('pointermove', onPointerMove);
            listEl.addEventListener('pointerup', onPointerUp);
            listEl.addEventListener('pointercancel', onPointerUp);
        }

        function onPointerMove(e) {
            if (!draggingRow) {
                return;
            }

            const desiredTop = e.clientY - grabOffsetY;
            const others = otherRows();
            const beforeRects = captureRects(others);

            reorderIfNeeded(desiredTop, beforeRects);
            animateToFromRects(others, beforeRects);

            // getBoundingClientRect() here already reflects any DOM move
            // above plus the transform from the previous tick, so we back
            // out that old transform to find the row's current natural
            // (un-transformed) position before applying the new one.
            const rect = draggingRow.getBoundingClientRect();
            const naturalTop = rect.top - draggingTranslateY;
            draggingTranslateY = desiredTop - naturalTop;
            draggingRow.style.transform = `translateY(${draggingTranslateY}px)`;
        }

        function onPointerUp(e) {
            if (!draggingRow) {
                return;
            }

            const row = draggingRow;
            try {
                row.releasePointerCapture(e.pointerId);
            } catch {
                // already released — fine
            }
            listEl.removeEventListener('pointermove', onPointerMove);
            listEl.removeEventListener('pointerup', onPointerUp);
            listEl.removeEventListener('pointercancel', onPointerUp);

            row.style.transition = `transform ${SETTLE_MS}ms ease`;
            row.style.transform = '';
            row.addEventListener('transitionend', function cleanup() {
                row.style.transition = '';
                row.classList.remove('dragging');
                row.removeEventListener('transitionend', cleanup);
            });

            const orderedIds = rows().map(r => parseInt(r.getAttribute('data-drag-id'), 10));
            draggingRow = null;
            dotNetRef.invokeMethodAsync('OnReorderedFromJs', orderedIds);
        }

        listEl.addEventListener('pointerdown', onPointerDown);

        const id = crypto.randomUUID();
        instances.set(id, { listEl, onPointerDown });
        return id;
    }

    function detach(id) {
        const instance = instances.get(id);
        if (instance) {
            instance.listEl.removeEventListener('pointerdown', instance.onPointerDown);
            instances.delete(id);
        }
    }

    return { attach, detach };
})();
