# Image storage

Set `Cloudinary__CloudName`, `Cloudinary__ApiKey` and `Cloudinary__ApiSecret` on the API only. Accounts outside the default region also need `Cloudinary__ApiBaseAddress`. Without these, everything except images works.

| | Dish photos | Receipts |
| --- | --- | --- |
| Delivery | public | `authenticated` (private) |
| Upload | staff, through the API | downloaded by the API from WhatsApp |
| Checks | JPEG, PNG or WebP by content, up to 5 MB | same, plus a fingerprint to spot reuse |
| Access | anyone | Owner or Finance, through a link that expires in minutes |
| Removal | when replaced or removed | after 90 days, or by finance once decided |

Only identifiers are stored in the database. If an account ignores the private setting, the API deletes the receipt and refuses it.

**Receipts uploaded by the old version used public delivery.** Delete them in Cloudinary if any were real: folder `payment-evidence`, delivery type `upload`.
