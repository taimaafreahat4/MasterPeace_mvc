(() => {
  const root = document.querySelector("[data-thread-messages][data-poll-url]");
  if (!root) return;
  let latest = root.dataset.last || "";
  const seen = new Set([...root.querySelectorAll("[data-message-id]")].map(node => node.dataset.messageId));
  const poll = async () => {
    try {
      const url = new URL(root.dataset.pollUrl, window.location.origin);
      if (latest) url.searchParams.set("after", latest);
      const response = await fetch(url, { credentials: "same-origin", headers: { "X-Requested-With": "XMLHttpRequest" } });
      if (!response.ok) return;
      const rows = await response.json();
      for (const row of rows) {
        latest = row.sentAt;
        if (seen.has(String(row.messageId))) continue;
        seen.add(String(row.messageId));
        const article = document.createElement("article");
        article.className = `communication-message ${row.senderRole === root.dataset.role ? "is-mine" : ""}`;
        article.dataset.messageId = row.messageId;
        const head = document.createElement("div");
        const sender = document.createElement("strong"); sender.textContent = row.sender;
        const time = document.createElement("time"); time.textContent = new Date(row.sentAt).toLocaleString();
        const body = document.createElement("p"); body.textContent = row.messageContent;
        head.append(sender, time); article.append(head, body); root.append(article);
      }
      if (rows.length) root.scrollTop = root.scrollHeight;
    } catch { /* The next refresh retries; the conversation remains available on page reload. */ }
  };
  setInterval(poll, 12000);
})();
