const overview = document.getElementById("rules");
const comparison = document.getElementById("compare");
const trend = document.getElementById("trend");
const chartText = getComputedStyle(document.body).color;
const chartGrid = "rgba(127, 137, 151, 0.18)";
Chart.defaults.color = chartText;
Chart.defaults.borderColor = chartGrid;

if (trend) {
    const points = JSON.parse(trend.dataset.points);
    new Chart(trend, {
        type: "line",
        data: {
            labels: points.map(item => "№" + item.UploadId),
            datasets: [{
                label: "Доля сообщений с нарушениями, %",
                data: points.map(item => Math.round(10000 * item.Failed / item.Total) / 100),
                pointRadius: 5,
                pointHitRadius: 12,
                backgroundColor: "#13756a",
                borderColor: "#13756a"
            }]
        },
        options: {
            responsive: true,
            maintainAspectRatio: false,
            scales: { y: { min: 0, max: 100, ticks: { callback: value => value + "%" } } },
            plugins: { legend: { display: false } },
            onClick(event, selected) {
                if (selected.length) {
                    const url = new URL(trend.dataset.url, window.location.origin);
                    url.searchParams.set("id", points[selected[0].index].UploadId);
                    window.location.assign(url);
                }
            }
        }
    });
}

if (overview && JSON.parse(overview.dataset.report).length > 0) {
    const rules = JSON.parse(overview.dataset.report);
    new Chart(overview, {
        type: "bar",
        data: {
            labels: rules.map(rule => rule.Name),
            datasets: [{
                label: "Сообщения с нарушениями",
                data: rules.map(rule => rule.Failed),
                backgroundColor: "#db584b",
                borderRadius: 5,
                maxBarThickness: 24
            }]
        },
        options: {
            responsive: true,
            maintainAspectRatio: false,
            indexAxis: "y",
            plugins: { legend: { display: false } },
            scales: {
                x: { beginAtZero: true, ticks: { precision: 0 } },
                y: { grid: { display: false }, ticks: { autoSkip: false } }
            },
            onHover(event, bars) {
                overview.style.cursor = bars.length ? "pointer" : "default";
            },
            onClick(event, bars) {
                if (!bars.length) {
                    return;
                }
                const rule = rules[bars[0].index];
                const url = new URL(overview.dataset.url, window.location.origin);
                url.searchParams.set("id", overview.dataset.id);
                url.searchParams.set("rule", rule.Name);
                url.searchParams.set("orderStatus", overview.dataset.status || "");
                url.searchParams.set("status", "failed");
                url.hash = "messages";
                window.location.assign(url);
            }
        }
    });
}

if (comparison) {
    const first = JSON.parse(comparison.dataset.first);
    const second = JSON.parse(comparison.dataset.second);
    new Chart(comparison, {
        type: "bar",
        data: {
            labels: first.map(rule => rule.Name),
            datasets: [
                { label: "Исходная", data: first.map(rule => rule.Rate), backgroundColor: "#96add4", borderRadius: 4 },
                { label: "Сравниваемая", data: second.map(rule => rule.Rate), backgroundColor: "#167568", borderRadius: 4 }
            ]
        },
        options: {
            responsive: true,
            maintainAspectRatio: false,
            indexAxis: "y",
            scales: {
                x: { beginAtZero: true, ticks: { callback: value => value + "%" } },
                y: { ticks: { autoSkip: false }, grid: { display: false } }
            },
            plugins: {
                legend: { position: "bottom" },
                tooltip: { callbacks: {
                    label: item => item.dataset.label + ": " + (item.parsed.x == null ? "—" : item.parsed.x.toFixed(2) + "%")
                } }
            }
        }
    });
}
