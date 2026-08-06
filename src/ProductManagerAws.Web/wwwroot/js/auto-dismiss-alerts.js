/**
 * Auto-Dismiss Alerts Component
 * 
 * Automatically dismisses alert elements that have a [data-auto-dismiss] attribute
 * after the specified timeout in milliseconds.
 * 
 * Usage: <div class="alert" data-auto-dismiss="5000">...</div>
 * The alert will be dismissed after 5000ms (5 seconds).
 */
(function () {
    'use strict';

    function dismissAlert(alertElement) {
        if (typeof bootstrap !== 'undefined' && bootstrap.Alert) {
            var bsAlert = bootstrap.Alert.getOrCreateInstance(alertElement);
            bsAlert.close();
        } else {
            // Fallback: fade out and remove
            alertElement.style.transition = 'opacity 0.3s ease';
            alertElement.style.opacity = '0';
            setTimeout(function () {
                alertElement.style.display = 'none';
                if (alertElement.parentNode) {
                    alertElement.parentNode.removeChild(alertElement);
                }
            }, 300);
        }
    }

    function bindAutoDismiss() {
        document.querySelectorAll('[data-auto-dismiss]').forEach(function (alert) {
            // Avoid binding multiple times
            if (alert.hasAttribute('data-auto-dismiss-bound')) return;
            alert.setAttribute('data-auto-dismiss-bound', 'true');

            var timeout = parseInt(alert.getAttribute('data-auto-dismiss'), 10);
            if (isNaN(timeout) || timeout <= 0) {
                timeout = 5000; // Default 5 seconds
            }

            setTimeout(function () {
                dismissAlert(alert);
            }, timeout);
        });
    }

    // Bind on DOMContentLoaded
    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', bindAutoDismiss);
    } else {
        bindAutoDismiss();
    }
})();
