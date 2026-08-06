/**
 * Confirmation Dialog Component
 * 
 * Intercepts click events on elements with [data-confirm] attribute.
 * Shows a browser confirm() dialog with the message from data-confirm.
 * If user cancels, prevents form submission / default action.
 * If user confirms, allows the action to proceed normally.
 */
(function () {
    'use strict';

    function handleConfirmClick(e) {
        var message = this.getAttribute('data-confirm');
        if (!message) return;

        if (!confirm(message)) {
            e.preventDefault();
            e.stopPropagation();
            return false;
        }
    }

    function bindConfirmDialogs() {
        document.querySelectorAll('[data-confirm]').forEach(function (element) {
            // Avoid binding multiple times
            if (element.hasAttribute('data-confirm-bound')) return;
            element.setAttribute('data-confirm-bound', 'true');
            element.addEventListener('click', handleConfirmClick);
        });
    }

    // Bind on DOMContentLoaded
    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', bindConfirmDialogs);
    } else {
        bindConfirmDialogs();
    }

    // Also use event delegation for dynamically added elements
    document.addEventListener('click', function (e) {
        var target = e.target.closest('[data-confirm]');
        if (!target) return;
        if (target.hasAttribute('data-confirm-bound')) return;

        var message = target.getAttribute('data-confirm');
        if (!message) return;

        if (!confirm(message)) {
            e.preventDefault();
            e.stopPropagation();
            return false;
        }
    }, true);
})();
