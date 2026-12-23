(function (index) {
    "use strict";

    var query = document.getElementById("query");
    var status = document.getElementById("search-status");
    var results = document.getElementById("search-results");

    function candidates(keywords) {
        var terms = keywords.join(" ").match(/[a-z0-9_]|[\u3400-\u9fff]/g) || [];
        var shortest = null;
        terms.forEach(function (term) {
            var hits = index.postings[term];
            if (hits instanceof Array && (shortest === null || hits.length < shortest.length)) {
                shortest = hits;
            }
        });
        return shortest === null ? index.topics : shortest.map(function (id) {
            return index.topics[id];
        });
    }

    function addResult(topic, position) {
        var item = document.createElement("li");
        var link = document.createElement("a");
        link.href = topic.file;
        link.appendChild(document.createTextNode(topic.title));
        item.appendChild(link);

        var excerpt = document.createElement("p");
        var start = Math.max(position - 30, 0);
        var end = Math.min(start + 125, topic.text.length);
        excerpt.appendChild(document.createTextNode(
            (start ? "…" : "") + topic.text.slice(start, end) + (end < topic.text.length ? "…" : "")));
        item.appendChild(excerpt);
        results.appendChild(item);
    }

    document.getElementById("search-form").onsubmit = function () {
        while (results.firstChild) {
            results.removeChild(results.firstChild);
        }
        var input = query.value.trim().toLowerCase();
        if (!input) {
            status.textContent = "请输入命令名或关键字。";
            return false;
        }

        var keywords = input.split(/\s+/);
        var count = 0;
        candidates(keywords).forEach(function (topic) {
            var text = topic.text.toLowerCase();
            if (keywords.every(function (word) { return text.indexOf(word) !== -1; })) {
                addResult(topic, text.indexOf(keywords[0]));
                count++;
            }
        });
        status.textContent = count ? "找到 " + count + " 个主题。" : "没有找到匹配的主题。";
        return false;
    };
}(window.crystalHelpSearch));
