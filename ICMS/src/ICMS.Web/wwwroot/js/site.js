document.addEventListener("DOMContentLoaded", function () {
    // Confirm destructive actions cleanly
    document.querySelectorAll("form[data-confirm]").forEach(function (form) {
        form.addEventListener("submit", function (e) {
            var message = form.getAttribute("data-confirm");
            if (message && !window.confirm(message)) {
                e.preventDefault();
            }
        });
    });
});
