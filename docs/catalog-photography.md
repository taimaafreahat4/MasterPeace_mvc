# Catalog photography refresh

The 80 expanded catalog products and all 40 category thumbnails now use locally stored photographs. Product titles and descriptions were revised to match the visible images without asserting unverified materials, capacities or compatibility. Public sample/illustration badges were removed and the dedicated catalog store is displayed as StockMind Collection.

The photographs show physical objects and apparel. Stock photography does not establish ownership or actual inventory availability. The catalog remains internally identifiable by its original SKU prefix; no supplier, order, review, revenue or stock verification was invented by this change.

Sources and licensing links are recorded in catalog-photography-assignments.json; search candidates are in catalog-photography-manifest.json. Photos marked Existing project photo were already supplied with this project. Photographer names and original descriptions can be found through each source link. New web photographs use the free Unsplash License; paid Unsplash+ images were excluded.

A visual contact-sheet review rejected texture-only sweater pictures, an unrelated bottle and several unclear room or portrait images. Existing product photography was reused where it showed the garment more clearly. Four older mismatched catalog files (olive oil, water bottle, power bank, storage box) were also replaced. Their original bytes are backed up under App_Data/CatalogPhotoBackups/legacy-images. The two original thumbnails per expanded category are retained as unused files for reversibility.

A Development-only refresh command, `dotnet run -- refresh-catalog-photos`, updates the previously seeded catalog rows. It validates all 80 replacement files before writing, saves prior names/descriptions/image links under App_Data/CatalogPhotoBackups, preserves uploaded seller photos, and does not change quantities, prices, orders or financial records. Repeating it makes no further data changes.

Chrome was requested and attempted through Computer Use. The local browser connector was unavailable and the native Chrome window remained minimized after attempting to launch it, so image research used the web tool. No Chrome search was claimed as completed.

Local database result: 80 existing product records updated successfully. Restart the running development server to load the new compiled category thumbnails, badges and presentation rules.
