(() => {
  const page = document.querySelector(".df-live");
  const locale = page?.lang === "ar" ? "ar-JO" : "en-JO";
  const formatter = new Intl.NumberFormat(locale);
  if (!window.matchMedia("(prefers-reduced-motion: reduce)").matches) {
    document.querySelectorAll("[data-forecast-count]").forEach(counter => {
      const target = Number(counter.dataset.forecastCount);
      if (!Number.isFinite(target)) return;
      const start = performance.now();
      const duration = 650;
      const animate = now => {
        const progress = Math.min(1, (now - start) / duration);
        const eased = 1 - Math.pow(1 - progress, 3);
        counter.textContent = formatter.format(Math.round(target * eased));
        if (progress < 1) requestAnimationFrame(animate);
      };
      requestAnimationFrame(animate);
    });
  }

  const chart = document.querySelector(".df-live-chart-frame");
  const output = document.querySelector("[data-forecast-tooltip]");
  if (chart && output) {
    const idleText = output.textContent;
    const describe = target => {
      const title = target.closest("rect, circle")?.querySelector("title")?.textContent?.trim();
      if (title) output.textContent = title.replace(/\s+/g, " ");
    };

    chart.addEventListener("pointerover", event => describe(event.target));
    chart.addEventListener("focusin", event => describe(event.target));
    chart.addEventListener("pointerleave", () => { output.textContent = idleText; });
    chart.addEventListener("focusout", event => {
      if (!chart.contains(event.relatedTarget)) output.textContent = idleText;
    });
  }

  document.querySelectorAll("form[data-forecast-auto]").forEach(form => {
    const submitForChange = event => {
      if (event.target.matches("select, input[type=radio], input[type=checkbox]:not(:disabled)")) {
        const button = form.querySelector('button[type="submit"]');
        if (form.dataset.submitting === "true") return;
        form.dataset.submitting = "true";
        form.setAttribute("aria-busy", "true");
        if (button) {
          button.disabled = true;
          button.dataset.originalText = button.textContent;
          button.textContent = form.dataset.loadingLabel || button.textContent;
        }
        form.requestSubmit();
      }
    };
    form.addEventListener("change", submitForChange);
  });

  const stockPlan = document.querySelector("[data-stock-plan]");
  if (stockPlan) {
    const quantity = stockPlan.querySelector("[data-stock-quantity]");
    const difference = stockPlan.querySelector("[data-stock-difference]");
    const heading = stockPlan.querySelector("[data-stock-heading]");
    const message = stockPlan.querySelector("[data-stock-message]");
    const status = stockPlan.querySelector("[data-stock-status]");
    const result = stockPlan.querySelector("[data-stock-result]");
    const resultLabel = stockPlan.querySelector("[data-stock-result-label]");
    const expected = Number(stockPlan.dataset.expected);
    let stock = Number(stockPlan.dataset.currentStock);
    let displayedStock = stock;
    let displayedDifference = Math.abs(stock - expected);
    const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)").matches;

    const animateNumber = (element, previous, target) => {
      cancelAnimationFrame(element.countFrame);
      if (reducedMotion || previous === target) {
        element.textContent = formatter.format(target);
        return;
      }
      const started = performance.now();
      const duration = 260;
      const draw = now => {
        const progress = Math.min(1, (now - started) / duration);
        const eased = 1 - Math.pow(1 - progress, 3);
        element.textContent = formatter.format(Math.round(previous + (target - previous) * eased));
        if (progress < 1) element.countFrame = requestAnimationFrame(draw);
      };
      element.countFrame = requestAnimationFrame(draw);
    };

    const updateStockPlan = () => {
      const enough = stock >= expected;
      const amount = enough ? stock - expected : expected - stock;
      animateNumber(quantity, displayedStock, stock);
      displayedStock = stock;
      heading.textContent = enough ? stockPlan.dataset.enough : stockPlan.dataset.short;
      message.textContent = (enough ? stockPlan.dataset.left : stockPlan.dataset.needed).replace("{0}", formatter.format(amount));
      status.classList.toggle("is-enough", enough);
      status.classList.toggle("is-short", !enough);
      result.classList.toggle("is-enough", enough);
      result.classList.toggle("is-short", !enough);
      resultLabel.textContent = enough ? stockPlan.dataset.leftLabel : stockPlan.dataset.neededLabel;
      animateNumber(difference, displayedDifference, amount);
      displayedDifference = amount;
    };

    stockPlan.querySelectorAll("[data-stock-step]").forEach(button => {
      button.addEventListener("click", () => {
        const step = Number(button.dataset.stockStep);
        stock = Math.max(0, Math.min(1_000_000, stock + step));
        updateStockPlan();
      });
    });
  }

})();
