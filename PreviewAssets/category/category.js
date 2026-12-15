
document.addEventListener("DOMContentLoaded", () => {
    "use strict";

    document.querySelectorAll(".market-page .category-image img").forEach(image => {
        const usePlaceholder = () => {
            if (image.classList.contains("category-placeholder")) return;
            image.src = "/github-assets/Images/product-placeholder.svg";
            image.classList.add("category-placeholder");
        };
        image.addEventListener("error", usePlaceholder);
        if (image.complete && image.naturalWidth === 0) usePlaceholder();
    });

    // =========================
    // ELEMENTS
    // =========================

    const $ = (selector) => document.querySelector(selector);

    const productsGrid = $("#productsGrid");
    const categoryButtons = document.querySelectorAll(".category-card");
    const sortSelect = $("#sortSelect");
    const trendsButton = $("#trendsButton");
    const resultsCount = $("#resultsCount");
    const search = $("#marketSearch");
    const saleMethod = $("#marketSellingMethod");
    const maxPrice = $("#marketMaxPrice");
    const minStock = $("#marketMinStock");
    const resultsTitle = $("#marketResultsTitle");

    const productDetailsPage = $("#productDetailsPage");
    const backToProducts = $("#backToProducts");

    const detailsCategory = $("#detailsCategory");
    const detailsProductName = $("#detailsProductName");
    const detailsDescription = $("#detailsDescription");
    const detailsCategoryName = $("#detailsCategoryName");
    const detailsBrand = $("#detailsBrand");
    const detailsMinimum = $("#detailsMinimum");
    const minimumOrderText = $("#minimumOrderText");
    const availableStockText = $("#availableStockText");
    const quantityMinimum = $("#quantityMinimum");

    const detailsEmoji = $("#detailsEmoji");
    const thumbnails = document.querySelectorAll(".thumbnail");

    const minusButton = $("#minusButton");
    const plusButton = $("#plusButton");
    const quantityValue = $("#quantityValue");
    const unitPrice = $("#unitPrice");
    const totalPrice = $("#totalPrice");
    const totalCalculation = $("#totalCalculation");
    const addToCartButton = $("#addToCartButton");

    const categoriesSection = $(".categories-section");
    const productsSection = $(".products-section");

    if (!productsGrid) {
        console.error("Missing #productsGrid in category.html");
        return;
    }

    // =========================
    // CATEGORIES
    // =========================

    const databaseMarket = window.stockMindMarket;
    const categoryNames = databaseMarket ? Object.fromEntries(databaseMarket.categories.map(category => [String(category.id), category.name])) : {
        clothing: "Clothing",
        shoes: "Shoes",
        cosmetics: "Cosmetics",
        electronics: "Electronics",
        home: "Home & Living",
        books: "Books",
        toys_baby: "Toys & Baby",
        grocery: "Grocery",
        sports: "Sports",
        bags: "Bags & Accessories",
        auto: "Automotive",
        other: "Other"
    };

    // Accept both category slugs and the labels
    // used in the seller form.
    function normalizeCategory(value) {
        const category = String(value || "")
            .trim()
            .toLowerCase()
            .replace(/[_-]+/g, " ")
            .replace(/\s+/g, " ");

        const aliases = {
            "all": "all",
            "clothing": "clothing",
            "clothes": "clothing",
            "fashion": "clothing",
            "shoes": "shoes",
            "footwear": "shoes",

            "cosmetic": "cosmetics",
            "cosmetics": "cosmetics",
            "beauty": "cosmetics", "beauty & personal care": "cosmetics",

            "electronic": "electronics",
            "electronics": "electronics",
            "phone & electronics": "electronics",
            "phones & electronics": "electronics",
            "phone electronics": "electronics",
            "phones electronics": "electronics",

            "home": "home",
            "home living": "home",
            "home & living": "home", "home & kitchen": "home",

            "book": "books",
            "books": "books",

            "toy": "toys_baby",
            "toys": "toys_baby",
            "baby": "toys_baby",
            "toys baby": "toys_baby",
            "toys & baby": "toys_baby",
            "baby products": "toys_baby",

            "grocery": "grocery",
            "groceries": "grocery",
            "food": "grocery",

            "sport": "sports",
            "sports": "sports",

            "bag": "bags",
            "bags": "bags",
            "bags & accessories": "bags",
            "accessories": "bags",

            "auto": "auto",
            "automotive": "auto",
            "car": "auto"
        };

        return aliases[category] || (category ? "other" : "");
    }

    const listingsKey = "stockMindMarketplaceListings";

    function readListings(key) {
        try {
            const rows = JSON.parse(localStorage.getItem(key) || "[]");
            return Array.isArray(rows) ? rows : [];
        } catch {
            return [];
        }
    }

    const categoryProducts = Object.fromEntries(
        Object.keys(categoryNames).map(category => [category, []])
    );
    const legacyListings = new Map((databaseMarket ? [] : readListings("sellerProducts"))
        .filter(item => item?.id)
        .map(item => [String(item.id), item]));
    const approvedListings = databaseMarket?.listings ?? readListings(listingsKey)
        .filter(item => item?.id && item.sellerListed && item.approvalStatus === "approved");

    approvedListings.forEach(item => {
        const category = databaseMarket ? String(item.categoryId) : normalizeCategory(item.category || item.categoryName);
        if (!Object.hasOwn(categoryProducts, category)) return;

        const legacy = legacyListings.get(String(item.id));
        const gallery = [item.images, item.photos, legacy?.images, legacy?.photos].find(Array.isArray) || [];
        const images = [...new Set([item.image, ...gallery])]
            .filter(image => typeof image === "string" && image.trim());
        const sellingMethod = item.sellingMethod === "whole_lot" ? "whole_lot" : "regular";
        const quantity = Math.max(0, Number(item.quantity) || 0);
        const unitPrice = Number(item.price || item.sellingPrice || 0);
        categoryProducts[category].push({
            id: String(item.id),
            name: String(item.name || item.title || "Seller Product"),
            price: unitPrice,
            lotPrice: sellingMethod === "whole_lot" ? Number(item.lotPrice) || unitPrice * Number(item.lotUnits || quantity) : null,
            lotUnits: sellingMethod === "whole_lot" ? Math.max(1, Math.floor(Number(item.lotUnits) || quantity || 1)) : null,
            sellingMethod,
            oldPrice: Number(item.oldPrice) || 0,
            minimumOrder: sellingMethod === "whole_lot" ? 1 : Math.max(1, Math.floor(Number(item.minOrder) || 1)),
            quantity,
            badge: item.badge || "",
            brand: String(item.brand || item.seller || "Seller"),
            colors: Array.isArray(item.colors) ? item.colors : [],
            images,
            condition: item.condition || "New",
            description: item.description || "",
            sellerProduct: true,
            marketplaceListingId: item.marketplaceListingId || String(item.id),
            sellerId: item.sellerId || "",
            sellerEmail: item.sellerEmail || "",
            status: item.status || "available"
        });
    });

    // An admin review in another tab immediately refreshes buyer-visible products.
    window.addEventListener("storage", event => {
        if (!databaseMarket && (event.key === listingsKey || event.key === null)) window.location.reload();
    });

    // =========================
    // STATE
    // =========================

    let currentCategory = "all";
    let browseCategory = "all";
    let currentProduct = null;
    let currentQuantity = 1;
    let cartAddPending = false;
    let trendsOnly = false;
    let mainImageIndex = 0;

    const CART_KEY = "stockMindCart";

    // =========================
    // HELPERS
    // =========================

    function money(value) {
        return `JOD ${Number(value || 0).toFixed(2)}`;
    }

    function getPrice(product) {
        if (product?.sellingMethod === "whole_lot") {
            return Number(product.lotPrice) || Number(product.price) * Number(product.lotUnits || product.quantity || 1);
        }
        return Number(product.price) || 0;
    }

    function getMinimum(product) {
        if (product?.sellingMethod === "whole_lot") return 1;
        if (product.sellerProduct) return Math.max(1, Math.floor(Number(product.minimumOrder) || 1));

        return Math.max(
            1,
            Math.floor(Number(product.minimumOrder) || 1)
        );
    }

    function getProductImage(product, index = 0) {
        if (
            Array.isArray(product.images) &&
            product.images.length > 0
        ) {
            return product.images[
                ((index % product.images.length) + product.images.length)
                % product.images.length
            ];
        }

        return "";
    }

    function getCart() {
        try {
            const cart = JSON.parse(
                sessionStorage.getItem(CART_KEY) || "[]"
            );

            return Array.isArray(cart) ? cart : [];
        } catch {
            return [];
        }
    }

    function saveCart(cart) {
        sessionStorage.setItem(CART_KEY, JSON.stringify(cart));
        window.dispatchEvent(new Event("cartUpdated"));
    }

    function showNotice(message) {
        let notice = $("#categoryNotice");

        if (!notice) {
            notice = document.createElement("div");
            notice.id = "categoryNotice";
            notice.className = "category-notice";
            notice.setAttribute("role", "status");

            document.body.appendChild(notice);
        }

        notice.textContent = message;
        notice.hidden = false;

        clearTimeout(showNotice.timer);

        showNotice.timer = setTimeout(() => {
            notice.hidden = true;
        }, 2800);
    }

    // =========================
    // CART
    // =========================

    function showCartAdded(product) {
        if (currentProduct !== product || !addToCartButton) return;
        addToCartButton.textContent = "Added to cart ✓";
        window.clearTimeout(showCartAdded.timer);
        showCartAdded.timer = window.setTimeout(() => {
            if (currentProduct === product && addToCartButton.textContent === "Added to cart ✓") {
                addToCartButton.textContent = product.sellingMethod === "whole_lot" ? "Buy Entire Lot" : "Add to Cart";
            }
        }, 1400);
    }

    function setDatabaseFavorite(id, isFavorite, count) {
        const favorites = new Set((databaseMarket.favorites || []).map(String));
        if (isFavorite) favorites.add(String(id));
        else favorites.delete(String(id));
        databaseMarket.favorites = [...favorites];
        if (window.stockMindDatabaseHome) window.stockMindDatabaseHome.favoritesCount = count;
        window.dispatchEvent(new Event("favoritesUpdated"));
    }

    async function addProductToCart(product, quantity, category = currentCategory) {
        if (!product || cartAddPending) return;

        if (
            product.sellerProduct &&
            Number(product.quantity) <= 0
        ) {
            showNotice("This product is out of stock.");
            return;
        }

        if (["sold", "reserved"].includes(String(product.status || "").toLowerCase())) {
            showNotice(String(product.status).toLowerCase() === "reserved" ? "This lot is reserved." : "This product has sold out.");
            return;
        }

        const accountRole = databaseMarket && window.stockMindDatabaseHome?.user?.role;
        if (accountRole === "admin") {
            showNotice("Administrator accounts cannot place marketplace orders.");
            return;
        }

        const minimum = getMinimum(product);
        const amount = product.sellingMethod === "whole_lot"
            ? 1
            : Math.max(minimum, Math.floor(Number(quantity) || minimum));
        const availableUnits = Number(product.quantity) || 0;
        const unitsPerPurchase = product.sellingMethod === "whole_lot"
            ? Math.max(1, Math.floor(Number(product.lotUnits) || availableUnits || 1))
            : amount;
        if (product.sellerProduct && unitsPerPurchase > availableUnits) {
            showNotice("Only " + availableUnits + " units are available.");
            return;
        }

        const cart = databaseMarket ? [] : getCart();
        const existing = cart.find(item => String(item.id) === String(product.id));
        if (!databaseMarket && existing && product.sellingMethod === "whole_lot") {
            showNotice("This complete lot is already in your cart.");
            return;
        }
        if (!databaseMarket && existing && Number(existing.quantity || 0) + amount > availableUnits) {
            showNotice("Only " + availableUnits + " units are available.");
            return;
        }

        const lotUnits = Math.max(1, Math.floor(Number(product.lotUnits) || availableUnits || 1));
        if (databaseMarket) {
            cartAddPending = true;
            addToCartButton.disabled = true;

            try {
                const body = new FormData(document.getElementById("github-market-action"));
                body.set("id", product.id);
                body.set("quantity", String(amount));
                body.set("add", "true");

                const response = await fetch(databaseMarket.cartUrl, {
                    method: "POST",
                    credentials: "same-origin",
                    headers: { "X-Requested-With": "XMLHttpRequest", "Accept": "application/json" },
                    body
                });
                const result = await response.json();
                if (!response.ok || !result?.success || !Number.isInteger(result.cartCount) || result.cartCount < 0) {
                    showNotice(result?.message || "Could not add to your cart. Please try again.");
                    return;
                }

                window.stockMindDatabaseHome.cartCount = result.cartCount;
                window.dispatchEvent(new Event("cartUpdated"));
                showCartAdded(product);
            } catch {
                showNotice("Could not add to your cart. Please try again.");
            } finally {
                cartAddPending = false;
                if (currentProduct === product) addToCartButton.disabled = false;
            }
            return;
        }

        if (existing) {
            existing.quantity = Number(existing.quantity || 0) + amount;
        } else {
            cart.push({
                id: product.id,
                name: product.name,
                price: getPrice(product),
                unitPrice: Number(product.price) || 0,
                minimum: minimum,
                quantity: amount,
                maxQuantity: product.sellingMethod === "whole_lot" ? 1 : availableUnits || undefined,
                sellingMethod: product.sellingMethod || "regular",
                lotUnits: product.sellingMethod === "whole_lot" ? lotUnits : null,
                marketplaceListingId: product.marketplaceListingId || null,
                sellerId: product.sellerId || "",
                sellerEmail: product.sellerEmail || "",
                category,
                categoryName: categoryNames[category] || category,
                image: getProductImage(product, 0),
                seller: product.brand || "Stock Mind Supplier"
            });
        }

        saveCart(cart);
        showCartAdded(product);
    }
    // =========================
    // PRODUCT LIST
    // =========================

    function showProducts(category) {
        browseCategory = currentCategory = category;
        categoryButtons.forEach(button => {
            const selected = button.dataset.category === category;
            button.classList.toggle("active", selected);
            if (!button.hasAttribute("data-catalog-category")) button.setAttribute("aria-pressed", String(selected));
        });
        if (resultsTitle) resultsTitle.textContent = categoryNames[category] || "All products";

        productsGrid.replaceChildren();

        let products = [];

        if (category === "all") {
            Object.keys(categoryProducts).forEach(categoryKey => {
                categoryProducts[categoryKey].forEach(product => {
                    products.push({
                        product,
                        category: categoryKey
                    });
                });
            });
        } else {
            products = (categoryProducts[category] || []).map(product => ({
                product,
                category
            }));
        }

        const query = (search?.value || "").trim().toLowerCase();
        const method = saleMethod?.value || "all";
        const priceLimit = maxPrice?.valueAsNumber;
        const stockLimit = minStock?.valueAsNumber;
        products = products.filter(({product,category: productCategory}) => {
            const terms = [product.name, product.brand, categoryNames[productCategory]].join(" ").toLowerCase();
            const productMethod = product.sellingMethod || "regular";
            return (!query || query.split(/\s+/).every(term => terms.includes(term))) &&
                (method === "all" || method === productMethod) &&
                (!Number.isFinite(priceLimit) || getPrice(product) <= priceLimit) &&
                (!Number.isFinite(stockLimit) || Number(product.quantity) >= stockLimit);
        });

        if (trendsOnly) {
            products = products.filter(
                entry => entry.product.badge === "Trends"
            );
        }

        const sortValue = sortSelect?.value || "recommended";

        if (sortValue === "price-low") {
            products.sort(
                (a, b) => getPrice(a.product) - getPrice(b.product)
            );
        } else if (sortValue === "price-high") {
            products.sort(
                (a, b) => getPrice(b.product) - getPrice(a.product)
            );
        } else if (sortValue === "name") {
            products.sort(
                (a, b) => a.product.name.localeCompare(b.product.name)
            );
        }

        if (resultsCount) {
            resultsCount.textContent =
                `${products.length} ${products.length === 1 ? "product" : "products"}`;
        }

        if (products.length === 0) {
            const empty = document.createElement("div");
            empty.className = "no-products";

            const title = document.createElement("h3");
            title.textContent = approvedListings.length ? "No products match" : "No approved products yet";

            const text = document.createElement("p");
            text.textContent =
                approvedListings.length ? "Try another category or adjust your filters." : "Products appear here after admin approval.";

            const reset = document.createElement("button");
            reset.type = "button";
            reset.className = "market-reset";
            reset.textContent = "Show all products";
            reset.addEventListener("click", () => {
                [search, maxPrice, minStock].forEach(input => { if (input) input.value = ""; });
                if (saleMethod) saleMethod.value = "all";
                trendsOnly = false;
                trendsButton?.classList.remove("active");
                trendsButton?.setAttribute("aria-pressed", "false");
                showProducts("all");
                search?.focus();
            });
            empty.append(title, text);
            if (approvedListings.length) empty.append(reset);
            productsGrid.appendChild(empty);
            return;
        }

        products.forEach(entry => {
            productsGrid.appendChild(
                createProductCard(entry.product, entry.category)
            );
        });
    }

    // =========================
    // PRODUCT CARD
    // =========================

    function createProductCard(product, category) {
        const card = document.createElement("article");
        card.className = "product-card";

        const imageBox = document.createElement("div");
        imageBox.className = "product-image";
        // FAVORITE BUTTON

const favoriteButton = document.createElement("button");

favoriteButton.className = "favorite-button";

favoriteButton.innerHTML = "♡";

favoriteButton.type = "button";


function getFavorites(){
    if (databaseMarket) return databaseMarket.favorites.map(id => ({ id: String(id) }));

    return JSON.parse(
        localStorage.getItem("stockMindFavorites")
        || "[]"
    );

}



function saveFavorites(items){

    localStorage.setItem(
        "stockMindFavorites",
        JSON.stringify(items)
    );

}



function updateFavoriteIcon(){

    const favorites = getFavorites();

    const exists = favorites.some(
        item => item.id === product.id
    );


    favoriteButton.innerHTML =
    exists ? "♥" : "♡";


    favoriteButton.classList.toggle(
        "active",
        exists
    );

}


updateFavoriteIcon();



favoriteButton.onclick = async function(e){

    e.stopPropagation();


    if (databaseMarket) {
        if (window.stockMindDatabaseHome?.user?.role !== "buyer") {
            showNotice("Sign in as a buyer to save products to favorites.");
            return;
        }

        const wasFavorite = getFavorites().some(item => item.id === product.id);
        const previousFavorites = [...databaseMarket.favorites];
        const previousCount = Number(window.stockMindDatabaseHome.favoritesCount) || 0;
        const nextFavorite = !wasFavorite;
        favoriteButton.disabled = true;
        favoriteButton.classList.add("is-saving");
        setDatabaseFavorite(product.id, nextFavorite, Math.max(0, previousCount + (nextFavorite ? 1 : -1)));
        updateFavoriteIcon();

        try {
            const token = document.querySelector('#github-market-action input[name="__RequestVerificationToken"]')?.value;
            if (!token) throw new Error("Missing request token");

            const response = await fetch(databaseMarket.favoriteUrl, {
                method: "POST",
                credentials: "same-origin",
                headers: { "X-Requested-With": "XMLHttpRequest", "Accept": "application/json" },
                body: new URLSearchParams({
                    id: product.id,
                    remove: String(wasFavorite),
                    __RequestVerificationToken: token
                })
            });
            if (!response.ok) throw new Error("Favorite request failed");

            const result = await response.json();
            if (!result.success) throw new Error("Favorite was not saved");
            setDatabaseFavorite(product.id, result.isFavorite, Number(result.favoritesCount) || 0);
            updateFavoriteIcon();
            showNotice(result.isFavorite ? "Added to favorites." : "Removed from favorites.");
        } catch {
            databaseMarket.favorites = previousFavorites;
            if (window.stockMindDatabaseHome) window.stockMindDatabaseHome.favoritesCount = previousCount;
            window.dispatchEvent(new Event("favoritesUpdated"));
            updateFavoriteIcon();
            showNotice("Could not update favorites. Please try again.");
        } finally {
            favoriteButton.disabled = false;
            favoriteButton.classList.remove("is-saving");
        }
        return;
    }

    let favorites = getFavorites();


    const exists = favorites.some(
        item=>item.id === product.id
    );


    if(exists){

        favorites =
        favorites.filter(
            item=>item.id !== product.id
        );


    }else{


        favorites.push({

            id:product.id,

            name:product.name,

            price:product.price,

            image:getProductImage(product,0),

            brand:product.brand

        });


    }


    saveFavorites(favorites);


    updateFavoriteIcon();


    if(window.updateFavoriteCount){

        window.updateFavoriteCount();

    }


};





imageBox.appendChild(favoriteButton);

        if (product.badge) {
            const badge = document.createElement("span");
            badge.className = "product-badge";
            badge.textContent = `✦ ${product.badge}`;
            imageBox.appendChild(badge);
        }

        const image = document.createElement("img");
        image.className = "product-main-photo";
        image.alt = product.name;
        image.loading = "lazy";

        const firstImage = getProductImage(product, 0);

        if (firstImage) {
            image.src = firstImage;
        } else {
            image.hidden = true;
        }

        const fallback = document.createElement("div");
        fallback.className = "image-error";
        fallback.setAttribute("role", "img");
        fallback.setAttribute("aria-label", `${product.name} image unavailable`);
        fallback.innerHTML = '<img src="/github-assets/Images/product-placeholder.svg" alt="">';
        fallback.hidden = Boolean(firstImage);

        imageBox.append(image, fallback);

        image.addEventListener("error", () => {
            image.hidden = true;
            fallback.hidden = false;
        });
        image.addEventListener("load", () => {
            image.hidden = false;
            fallback.hidden = true;
        });

        // Rotate through the product's own photos while hovering.
        let hoverInterval = null;
        let imageIndex = 0;

        imageBox.addEventListener("mouseenter", () => {
            if (!product.images || product.images.length < 2) return;

            clearInterval(hoverInterval);

            hoverInterval = setInterval(() => {
                imageIndex = (imageIndex + 1) % product.images.length;
                if (!imageBox.isConnected) { clearInterval(hoverInterval); return; }
                image.src = product.images[imageIndex];
            }, 1500);
        });

        imageBox.addEventListener("mouseleave", () => {
            clearInterval(hoverInterval);
            imageIndex = 0;

            const originalImage = getProductImage(product, 0);

            if (originalImage) {
                image.src = originalImage;
            }
        });

        const cartButton = document.createElement("button");
        cartButton.className = "product-cart-button add-to-cart-text";
        cartButton.type = "button";
        const unavailable = product.status === "sold" || product.status === "reserved" || (product.sellerProduct && Number(product.quantity) <= 0);
        cartButton.disabled = unavailable;
        cartButton.textContent = unavailable ? (product.status === "reserved" ? "Reserved" : "Sold out") : product.sellingMethod === "whole_lot" ? "Review complete lot" : "Choose quantity";
        cartButton.setAttribute(
            "aria-label",
            product.sellingMethod === "whole_lot"
                ? `Review ${product.name} and choose the complete lot`
                : `View ${product.name} details and choose a quantity`
        );



        const info = document.createElement("div");
        info.className = "product-info";

        const brand = document.createElement("div");
        brand.className = "product-brand";
        brand.textContent = product.brand || "Stock Mind";

        const name = document.createElement("h3");
        name.className = "product-name";
        name.textContent = product.name;

        const priceRow = document.createElement("div");
        priceRow.className = "product-price-row";

        const price = document.createElement("strong");
        price.className = "product-price";
        price.textContent = money(getPrice(product));
        priceRow.appendChild(price);

        if (product.sellingMethod === "whole_lot") {
            const lotLabel = document.createElement("span");
            lotLabel.className = "product-old-price";
            lotLabel.textContent = "Complete lot";
            priceRow.appendChild(lotLabel);
        } else {
            const unit = document.createElement("span");
            unit.className = "product-unit";
            unit.textContent = "/ unit";
            priceRow.appendChild(unit);
        }

        if (Number(product.oldPrice) > getPrice(product)) {
            const oldPrice = document.createElement("span");
            oldPrice.className = "product-old-price";
            oldPrice.textContent = money(product.oldPrice);
            priceRow.appendChild(oldPrice);
        }

        const meta = document.createElement("div");
        meta.className = "product-meta";

        const sold = document.createElement("span");
        sold.textContent = product.sellerProduct
            ? `${product.quantity} available`
            : `${Number(product.sold || 0).toLocaleString()} sold`;

        const minimum = document.createElement("span");
        minimum.textContent = product.sellingMethod === "whole_lot"
            ? `${product.quantity} pieces · whole lot`
            : product.sellerProduct
            ? `Min. ${getMinimum(product)} unit${getMinimum(product) === 1 ? "" : "s"}`
            : `Min. ${getMinimum(product)}`;

        meta.append(sold, minimum);

        const bottom = document.createElement("div");
        bottom.className = "product-bottom product-card-actions";

        const colors = document.createElement("div");
        colors.className = "color-options";

        (product.colors || []).forEach((color, index) => {
            const dot = document.createElement("span");
            dot.className = `color-dot${index === 0 ? " active" : ""}`;
            dot.style.backgroundColor = color;
            colors.appendChild(dot);
        });

        const detailsButton = document.createElement("button");
        detailsButton.className = "view-details-button";
        detailsButton.type = "button";
        detailsButton.textContent = "View details";

        if (colors.children.length) info.append(colors);
        bottom.append(detailsButton, cartButton);
        info.prepend(brand, name, priceRow, meta);
        info.append(bottom);
        card.append(imageBox, info);

        cartButton.addEventListener("click", () => {
            openProductDetails(product, category);
        });

        detailsButton.addEventListener("click", () => {
            openProductDetails(product, category);
        });

        // Clicking the photo opens product details.
        image.addEventListener("click", () => {
            openProductDetails(product, category);
        });

        return card;
    }

    // =========================
    // PRODUCT DETAILS
    // =========================

    function openProductDetails(product, category) {
        currentProduct = product;
        currentCategory = category;
        currentQuantity = getMinimum(product);
        mainImageIndex = 0;

        if (categoriesSection) categoriesSection.style.display = "none";
        if (productsSection) productsSection.style.display = "none";
        if (productDetailsPage) productDetailsPage.style.display = "block";

        if (detailsCategory) {
            detailsCategory.textContent = categoryNames[category] || category;
        }

        if (detailsProductName) {
            detailsProductName.textContent = product.name || "Product";
        }

        if (detailsDescription) {
            detailsDescription.textContent = product.description ||
                "Review the price, available stock, and order size before adding this item to your cart.";
        }

        if (detailsCategoryName) {
            detailsCategoryName.textContent =
                categoryNames[category] || category;
        }

        if (detailsBrand) {
            detailsBrand.textContent = product.brand || "Stock Mind";
        }

        if (detailsMinimum) {
            detailsMinimum.textContent = product.sellingMethod === "whole_lot"
                ? `${product.quantity} pieces in this complete lot`
                : product.sellerProduct
                ? `${product.quantity} units available`
                : `${getMinimum(product)} units`;
        }

        if (minimumOrderText) {
            minimumOrderText.textContent = product.sellingMethod === "whole_lot"
                ? "Entire lot only"
                : product.sellerProduct
                ? `Minimum ${getMinimum(product)} unit${getMinimum(product) === 1 ? "" : "s"}`
                : `${getMinimum(product)} units`;
        }

        if (availableStockText) {
            const available = Math.max(0, Math.floor(Number(product.quantity) || 0));
            availableStockText.textContent = `${available.toLocaleString()} unit${available === 1 ? "" : "s"}`;
        }

        if (quantityMinimum) {
            quantityMinimum.textContent = String(getMinimum(product));
        }

        const unitLabel = document.querySelector(".unit-price span");
        const unitSuffix = document.querySelector(".unit-price small");
        if (unitLabel) unitLabel.textContent = product.sellingMethod === "whole_lot" ? "Lot Total" : "Unit Price";
        if (unitSuffix) unitSuffix.textContent = product.sellingMethod === "whole_lot" ? `(${money(product.price)} × ${Number(product.quantity).toLocaleString()} pieces)` : "/ unit";
        if (addToCartButton) {
            const unavailable = product.status === "sold" || product.status === "reserved" || (product.sellerProduct && Number(product.quantity) <= 0);
            addToCartButton.disabled = unavailable;
            addToCartButton.textContent = unavailable ? (product.status === "reserved" ? "Reserved" : "Sold out") : product.sellingMethod === "whole_lot" ? "Buy Entire Lot" : "Add to Cart";
        }

        const firstImage = getProductImage(product, 0);
        setMainProductImage(firstImage);

        thumbnails.forEach((thumbnail, index) => {
            thumbnail.replaceChildren();
            thumbnail.classList.toggle("active", index === 0);

            const imageUrl = getProductImage(product, index);

            if (!imageUrl) {
                thumbnail.hidden = true;
                return;
            }

            thumbnail.hidden = false;

            const image = document.createElement("img");
            image.src = imageUrl;
            image.alt = `${product.name} image ${index + 1}`;

            image.addEventListener("error", () => {
                thumbnail.hidden = true;
            }, { once: true });

            thumbnail.appendChild(image);

            thumbnail.onclick = () => {
                mainImageIndex = index;
                setMainProductImage(imageUrl);

                thumbnails.forEach(item => {
                    item.classList.remove("active");
                });

                thumbnail.classList.add("active");
            };
        });

        if (plusButton) {
            plusButton.disabled = product.sellingMethod === "whole_lot" || (product.sellerProduct && currentQuantity >= Number(product.quantity));
        }

        updateTotal();

        window.scrollTo({
            top: 0,
            behavior: "smooth"
        });
    }

    function setMainProductImage(imageUrl) {
        if (!detailsEmoji) return;

        detailsEmoji.replaceChildren();

        if (!imageUrl) {
            detailsEmoji.textContent = "🛍️";
            return;
        }

        const image = document.createElement("img");
        image.className = "details-main-photo";
        image.src = imageUrl;
        image.alt = currentProduct?.name || "Product";

        image.addEventListener("error", () => {
            image.remove();
            detailsEmoji.textContent = "🛍️";
        }, { once: true });

        detailsEmoji.appendChild(image);
    }

    function updateTotal() {
        if (!currentProduct) return;

        const price = getPrice(currentProduct);
        const total = currentQuantity * price;

        if (quantityValue) {
            quantityValue.textContent = String(currentQuantity);
        }

        if (unitPrice) {
            unitPrice.textContent = money(price);
        }

        if (totalPrice) {
            totalPrice.textContent = money(total);
        }

        if (totalCalculation) {
            totalCalculation.textContent = currentProduct.sellingMethod === "whole_lot"
                ? `Complete lot · ${currentProduct.quantity} pieces`
                : `${currentQuantity} units × ${money(price)}`;
        }

        if (minusButton) {
            minusButton.disabled = currentProduct.sellingMethod === "whole_lot" || currentQuantity <= getMinimum(currentProduct);
        }

        if (plusButton) {
            plusButton.disabled = currentProduct.sellingMethod === "whole_lot" || (currentProduct.sellerProduct && currentQuantity >= Number(currentProduct.quantity));
        }
    }

    // =========================
    // QUANTITY BUTTONS
    // =========================

    minusButton?.addEventListener("click", () => {
        if (!currentProduct) return;

        currentQuantity = Math.max(
            getMinimum(currentProduct),
            currentQuantity - 1
        );

        updateTotal();
    });

    plusButton?.addEventListener("click", () => {
        if (!currentProduct) return;

        if (
            currentProduct.sellerProduct &&
            currentQuantity >= Number(currentProduct.quantity)
        ) {
            showNotice("You reached the available quantity.");
            return;
        }

        currentQuantity++;
        updateTotal();
    });

    addToCartButton?.addEventListener("click", () => {
        if (!currentProduct) return;

        addProductToCart(currentProduct, currentQuantity);
    });

    backToProducts?.addEventListener("click", () => {
        if (productDetailsPage) {
            productDetailsPage.style.display = "none";
        }

        if (categoriesSection) categoriesSection.style.display = "";
        if (productsSection) productsSection.style.display = "";

        currentProduct = null;

        showProducts(browseCategory);

        window.scrollTo({
            top: 0,
            behavior: "smooth"
        });
    });

    // =========================
    // CATEGORY BUTTONS
    // =========================

    categoryButtons.forEach(button => {
        if (button.hasAttribute("data-catalog-category")) return;
        button.addEventListener("click", () => {
            categoryButtons.forEach(item => {
                item.classList.remove("active");
            });

            button.classList.add("active");

            currentCategory = normalizeCategory(button.dataset.category)
                || button.dataset.category
                || "clothing";

            trendsOnly = false;
            trendsButton?.classList.remove("active");
            trendsButton?.setAttribute("aria-pressed", "false");

            showProducts(currentCategory);
        });
    });

    [sortSelect, saleMethod].forEach(control => control?.addEventListener("change", () => showProducts(browseCategory)));
    [search, maxPrice, minStock].forEach(control => control?.addEventListener("input", () => showProducts(browseCategory)));

    trendsButton?.addEventListener("click", () => {
        trendsOnly = !trendsOnly;
        trendsButton.classList.toggle("active", trendsOnly);
        trendsButton.setAttribute("aria-pressed", String(trendsOnly));
        showProducts(browseCategory);
    });

    // =========================
    // START PAGE
    // =========================

    const requestedCategory = new URLSearchParams(location.search).get("category");
    const initialCategory = databaseMarket
        ? String(databaseMarket.initialCategoryId ?? Object.keys(categoryNames).find(key => requestedCategory
            && normalizeCategory(categoryNames[key]) !== "other"
            && normalizeCategory(categoryNames[key]) === normalizeCategory(requestedCategory)) ?? "all")
        : normalizeCategory(requestedCategory) || "all";
    showProducts(initialCategory);
});
