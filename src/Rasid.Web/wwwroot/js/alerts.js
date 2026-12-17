// Live low-stock alerts. The server sends them only to this company's users (AlertsHub).
// Everything is written with textContent, so an item name can never become markup.
(function () {
    "use strict";

    var region = document.getElementById("alerts");
    if (!region || !window.signalR) {
        return;
    }

    var english = document.documentElement.lang === "en";
    var shown = 3;
    var stayMs = 12000;
    var number = new Intl.NumberFormat("en-US", { maximumFractionDigits: 3 });

    function fill(template, values) {
        return template.replace(/\{(\w+)\}/g, function (_, key) { return values[key]; });
    }

    function nameOf(alert) {
        return english && alert.nameEn ? alert.nameEn : alert.nameAr;
    }

    function close(toast) {
        if (toast.parentNode) {
            toast.parentNode.removeChild(toast);
        }
    }

    function show(alert) {
        var toast = document.createElement("div");
        toast.className = "toast " + (alert.quantity <= 0 ? "out" : "low");

        var text = document.createElement("div");
        text.className = "toast-text";
        var title = document.createElement("strong");
        title.textContent = alert.quantity <= 0 ? region.dataset.outTitle : region.dataset.lowTitle;
        var body = document.createElement("span");
        body.textContent = fill(region.dataset.text, {
            item: nameOf(alert),
            warehouse: alert.warehouseName,
            left: number.format(alert.quantity),
            min: number.format(alert.reorderLevel)
        });
        text.appendChild(title);
        text.appendChild(body);
        toast.appendChild(text);

        if (region.dataset.receiveUrl) {
            var link = document.createElement("a");
            link.className = "button secondary small";
            link.href = region.dataset.receiveUrl + "?warehouseId=" + encodeURIComponent(alert.warehouseId) +
                "&itemId=" + encodeURIComponent(alert.itemId);
            link.textContent = region.dataset.receive;
            toast.appendChild(link);
        }

        var dismiss = document.createElement("button");
        dismiss.type = "button";
        dismiss.className = "icon-button toast-close";
        dismiss.setAttribute("aria-label", region.dataset.close);
        dismiss.textContent = "×";
        dismiss.addEventListener("click", function () { close(toast); });
        toast.appendChild(dismiss);

        region.insertBefore(toast, region.firstChild);
        while (region.children.length > shown) {
            close(region.lastChild);
        }

        // Leave it up while the pointer or keyboard is on it, so the receive link can still be reached.
        var timer = setTimeout(function () { close(toast); }, stayMs);
        toast.addEventListener("mouseenter", function () { clearTimeout(timer); });
        toast.addEventListener("focusin", function () { clearTimeout(timer); });
    }

    var connection = new signalR.HubConnectionBuilder()
        .withUrl("/hubs/alerts")
        .withAutomaticReconnect()
        .configureLogging(signalR.LogLevel.Warning)
        .build();

    connection.on("lowStock", function (alerts) {
        alerts.forEach(show);
    });

    connection.start().catch(function () {
        // No live alerts on this page; the dashboard list still shows everything that needs reordering.
    });
})();
