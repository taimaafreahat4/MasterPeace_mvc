# StockMind customer AI assistant

This module adds a customer-only assistant to public shopping pages. It is separate from the seller AI tools and does not replace the existing local `qwen2.5:7b` Ollama integration.

## What is implemented

- Floating StockMind AI launcher on public pages for guests and buyers only.
- General chat in Arabic, Jordanian Arabic, English and mixed language.
- Real catalog search using approved, active and available marketplace listings.
- Natural-language shopping search with basic budget extraction.
- Image upload validation for JPG, PNG and WEBP with a ten megabyte limit.
- A single message carries the shopper's photo and question and keeps both in the conversation history.
- Photo search uses the active StockMind category directory, listing details and available inventory.
- Product cards containing real names, prices, stores, images and links from the database.
- FLUX image generation with an explicit `AI-Generated Inspiration` label.
- Guest and authenticated customer conversation ownership checks.
- Persistent conversations, message attachments, product results and generated-image records.
- Conversation archive and feedback endpoints.
- Dark-mode-ready assistant styles, responsive mobile layout and reduced-motion support.

## Models and providers

Customer chat and image analysis use `gemini-3.5-flash-lite` when a Gemini key is configured. Google accepts the chat messages and image inputs through its [OpenAI-compatible endpoint](https://aistudio.google.com/docs/openai). Without a Gemini key, a configured NVIDIA key enables `nvidia/nemotron-3.5-super-vl-120b-a12b` through NVIDIA's endpoint:

`https://integrate.api.nvidia.com/v1/chat/completions`

Image generation uses `black-forest-labs/flux.2-klein-4b` through the dedicated endpoint:

`https://ai.api.nvidia.com/v1/genai/black-forest-labs/flux.2-klein-4b`

The request formats were checked against the NVIDIA API references:

- https://build.nvidia.com/nvidia/nemotron-3.5-super-vl-120b-a12b/apireference
- https://build.nvidia.com/black-forest-labs/flux_2-klein-4b/apireference

Both chat providers receive text and `image_url` content parts. FLUX receives a JSON prompt with one 1024px sample and four steps. The application never sends hidden reasoning content to the browser.

Text search uses Arabic and English product names and model-generated search terms for unfamiliar wording. Combined requests return each available item and identify missing items. Product follow-ups read current offers for the latest results or the open product page. Order lookups are scoped to the authenticated buyer, and site help links to the corresponding StockMind pages.

The microphone button lets shoppers review a transcript before sending. Start voice conversation enables automatic sending after a pause, reads the reply aloud, then listens again. Closing the chat, hiding the tab, ending the mode or cancelling a request stops the voice session. The shopper can choose Arabic or English recognition.

Voice playback uses a matching device voice when available. The same Gemini key supports a cloud voice for assistant replies when the device has no matching voice or local playback fails.

## Configuration

Store the Gemini key in **StockMind → Manage User Secrets** in Visual Studio. Add `"CustomerAI:Gemini:ApiKey": "YOUR_NEW_GEMINI_KEY"` to the existing JSON object in `secrets.json`. The equivalent PowerShell command from the project directory is:

```powershell
dotnet user-secrets set "CustomerAI:Gemini:ApiKey" "YOUR_NEW_GEMINI_KEY"
```

On a deployed server, set `CustomerAI__Gemini__ApiKey` in the hosting environment. For NVIDIA chat or FLUX image generation, use the corresponding NVIDIA settings:

```powershell
dotnet user-secrets set "CustomerAI:Enabled" "true"
dotnet user-secrets set "CustomerAI:Nemotron:ApiKey" "YOUR_NVIDIA_KEY"
dotnet user-secrets set "CustomerAI:Flux:ApiKey" "YOUR_NVIDIA_KEY"
```

Equivalent environment variables:

```text
CustomerAI__Enabled=true
CustomerAI__Nemotron__ApiKey=YOUR_NVIDIA_KEY
CustomerAI__Flux__ApiKey=YOUR_NVIDIA_KEY
```

The configured model IDs, endpoints, context limit, result limit and upload limit live in the `CustomerAI` section of the app settings.

## Database

The migration `AddCustomerAi` creates:

- `CustomerAIConversations`
- `CustomerAIMessages`
- `CustomerAIAttachments`
- `CustomerAIProductResults`
- `CustomerAIGeneratedImages`
- `CustomerAIFeedback`

Apply migrations with:

```powershell
dotnet ef database update --context StockMindDb
```

Uploaded and generated files are stored outside `wwwroot` under `App_Data/customer-ai`. They are served only through the authenticated or guest-session-owned image endpoint.

## Routes

- `GET /api/customer-ai/status`
- `POST /api/customer-ai/chat` as multipart form data (`message`, optional `conversationId`, optional `image`)
- `POST /api/customer-ai/images/generate`
- `GET /api/customer-ai/conversations`
- `DELETE /api/customer-ai/conversations/{id}`
- `POST /api/customer-ai/messages/feedback`
- `GET /api/customer-ai/images/{storageKey}`

The launcher is injected from `Views/Preview/components/navbar.cshtml`, so the assistant is available on public pages that use the shared StockMind navbar. Seller and admin roles are blocked at the backend even if a route is called directly.

## Run and test

1. Set the Gemini or Nemotron chat key. Add the FLUX key if you want image generation.
2. Apply the migration.
3. Start the app with `dotnet run`.
4. Open `/Market` or the public home page.
5. Open the purple StockMind AI button.
6. Try a general question, a product request such as `black shoes under 50 JOD`, and an image upload.
7. Try `Create an image of an elegant black evening outfit` after configuring the FLUX key.

Use the `Database (SQL Server)` launch profile (`SitePreview=false`) when testing this feature. The
`Preview (no database)` profile intentionally serves static mock pages and does not register the customer AI API.
Restart the application after adding keys or applying the migration.

Build check:

```powershell
dotnet build StockMind.csproj --no-restore
```

## Known limitations

- Gemini compares a shortlist of seller photo uploads and local catalog photos. External photo URLs and photos over the comparison size limit use catalog details for ranking. An exact-photo label means the listing uses the same image bytes.
- The production chat endpoint is request/response based. The provider supports SSE streaming and can be added as a follow-up without changing the data model.
- Product attribute quality depends on the descriptions and category names already stored for the seller listing.
- Live provider requests require a valid key for the selected chat or image generation provider.

## Privacy and security

- Customer conversations are scoped to the authenticated customer or the current guest session.
- Sellers and admins cannot call the customer AI API.
- Merchant costs, supplier details, inventory-management data and admin records are never sent to the chat provider.
- Product cards are built from authorized database queries, not model-generated catalog data.
- Upload signatures are validated before storage. Files are stored outside the public static directory with randomized names.
- Do not upload private or sensitive information to the configured external provider.
