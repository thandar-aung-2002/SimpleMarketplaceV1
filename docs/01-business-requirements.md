
# SimpleMarketplace — Business Requirements

This document records the business requirements supplied in `01-business-requirements.md`, adapted to the SimpleMarketplace project. Its statements are product requirements, not instructions for how an AI assistant must behave. Where the source marks a decision unresolved or proposed, implementation must preserve that status until a product decision is made.

## 1. Project Overview

SimpleMarketplace is a multi-vendor e-commerce platform.

The platform allows registered users to purchase products and sell their own products using one account.

The system supports multiple independent stores, each owned by one registered user. A single user account can buy products and, subject to the one-store lifetime rule, sell products through its store.

## 2. User Management

### BR-001 — User Registration
- Initial user registration requires only an email address and password.
- No additional profile information is required during initial registration.
- Additional profile information may be collected after registration.
- Email addresses must be unique according to the Marketplace email-address policy.
- Passwords must be securely managed through ASP.NET Core Identity.
- Email addresses must be confirmed before being treated as verified.

### BR-002: User Login
- Registered users can log in.
- Users can log out.
- Authentication must be secure.

### BR-003: Single Account
- Every registered user can act as a buyer.
- Users do not need seller registration.
- A user can purchase products without owning a store.

## 3. Store Management

### BR-004: Create Store
- An authenticated user can create a store.
- A user account may own at most one store during its entire lifetime.
- A user who previously created a store cannot create another store, including after store suspension.
- A store must have a unique identifier.
- A store must have one owner.
- Store ownership cannot be transferred.
- Store creation requires a store name and required information.

**Acceptance criteria**
- An authenticated user who has never created a store can create their first store.
- An authenticated user who already owns a store cannot create a second store.
- An authenticated user who previously created and suspended a store cannot create a second store.
- Store creation uses the authenticated user's identity as the owner; a client-supplied owner identifier must not determine ownership.

### BR-005: Store Management
- Store owners can update their store information.
- Store owners can manage only their own stores.
- Other users cannot modify another user's store.
- Store closure is suspension, not permanent deletion.
- Suspending a store preserves the store record, owner, products, and historical order information.
- A suspended store cannot receive new purchases.
- Reactivating a store, if permitted, must reactivate the same store record and preserve the same owner.
- Store ownership cannot be changed or transferred through store management operations.

**Acceptance criteria**
- A store owner's suspension operation preserves the store record and its owner.
- An attempted purchase of a product from a suspended store is rejected and no order is created.
- Reactivating a suspended store uses the same store record and owner.
- A store ownership identifier cannot be changed through store management requests.
- A suspended store retains historical order information that remains available to appropriately authorized users.

## 4. Product Management

### BR-006: Product Creation
- Store owners can create products.
- Every product must belong to a store.
- Simple products without selectable options must have a product-level price and product-level inventory.
- Products with selectable options must use variants. Every variant must have its own price and independent inventory.
- Products and variants must have a name, description, price, and stock quantity as applicable.
- Product and variant prices must be greater than zero.
- Stock quantities cannot be negative.
- Every product must have a predefined unit of measurement.
- All variants of a product must use the same unit.
- Inventory supports decimal quantities with up to three decimal places.
- Sellers select the product unit from the predefined unit list; custom units are not supported.
- A product unit can be changed before the product's first order. Once used in an order, the unit cannot be changed.

### BR-007: Product Management
- Store owners can update their own products.
- Store owners can delete or deactivate their own products.
- Store owners cannot manage products belonging to other stores.
- Variants can be deactivated or archived.
- Variants used in orders cannot be permanently deleted.
- Product or variant deactivation prevents new purchases but does not invalidate existing orders or reservations.
- Product deletion is soft deletion/archive.
- Historical order information must be preserved.

### BR-008: Product Browsing
- Visitors can browse available products.
- Visitors can search and filter products.
- Buyers can view product details.
- Only active and available products can be purchased.
- Zero available stock means the product or variant cannot be purchased.
- Products belonging to a suspended store cannot be purchased.

## 5. Shopping Cart

### BR-009: Cart Management
- Authenticated buyers can add products to their cart.
- Buyers can update product quantities.
- Buyers can remove products from their cart.
- The system must validate product availability and stock.
- Cart availability checks do not reserve stock.
- Buyers must select a variant before adding a variant product to the cart.
- Cart and order quantities are positive whole units. Fractional on-hand stock may remain unavailable until at least one whole unit is available.

## 6. Order Management

### BR-010: Place Order
- Buyers can place orders.
- An order can contain products from multiple stores.
- Each participating store receives a separate StoreOrder.
- Buyers may request cancellation of an individual StoreOrder and must provide a reason. Each store decides independently; a request never affects another StoreOrder.
- The relevant seller approves or rejects a cancellation request. A buyer or seller may submit at most one request per StoreOrder.
- Requests are allowed while a StoreOrder is Pending or Processing, before shipment. A pending request blocks fulfillment status changes until the seller resolves it.
- Approval changes only the affected StoreOrder and its items to Cancelled, releases its reservations, and leaves on-hand stock unchanged. Rejection leaves the StoreOrder status and reservation unchanged.
- Cancellation requests and decisions notify both the buyer and relevant seller.
- Cancellation is not available after shipment. This rule applies to buyer and seller cancellation requests.
- Buyers confirm delivery for their own StoreOrders.
- The overall order is completed only when every StoreOrder reaches a final outcome.
- Delivered, rejected, and cancelled are conceptual final outcomes; pending or processing StoreOrders prevent overall order completion.
- A cancellation approval changes only the affected StoreOrder and its items to Cancelled. A rejection leaves fulfillment status and reservation unchanged.
- Delivery-exception states, evidence requirements, and resolution workflow are unresolved.
- The system must preserve product prices at purchase time.
- Stock availability must be validated when placing an order.
- Checkout is blocked when requested quantities exceed available stock.
- Insufficient-stock messages must identify the unavailable product or variant and available quantity.
- Stock is reserved for successful orders, tracked independently per StoreOrder, and not reserved when items are added to the cart.
- Cart and order quantities use positive integers; fractional stock remains unavailable to purchase until at least one whole unit is available.
- Pending StoreOrders retain reservations.
- Rejected StoreOrders release reservations.
- Cancellation requests alone do not release reservations.
- Reservations are released after cancellation is completed.
- A StoreOrder shipment deducts on-hand stock and releases the corresponding reservation.
- Sellers ship an entire StoreOrder in one shipment; partial shipments are not supported in the initial version.
- Backorders are not supported.
- Orders must belong to the purchasing user.

### BR-011: Seller Order Management
- Store owners can view orders containing their store's products.
- Store owners manage only their own StoreOrders and can process only their own store's order items.
- Store owners cannot access another store's private order information.
- A seller independently manages its own StoreOrder.
- A seller's rejection does not cancel StoreOrders belonging to other stores.
- A StoreOrder remains pending if the seller does not respond; it is not automatically rejected in the initial version.
- Only accepted StoreOrder portions are eligible for payment collection.
- Accepted status representation and determination of payment eligibility remain unresolved. No payment provider, payment-provider workflow, or payment status is approved.
- A seller may request cancellation of their accepted StoreOrder and must provide a reason.
- Cancellation is not available after shipment.
- Sellers may request cancellation only while their StoreOrder is Processing. The seller decides the request; approval changes it to Cancelled and releases its reservation, while rejection preserves the current status and reservation.
- A pending cancellation request blocks further fulfillment status changes until the seller decides.
- The relevant seller reviews buyer cancellation requests for their StoreOrders.
- Buyers and sellers are notified when a request is made and when the seller decides it.
- Sellers mark their own StoreOrders as shipped.
- Returns and refunds after shipment are deferred.
- Rejected StoreOrders release their reservations.
- Cancellation requests alone do not release reservations.
- Reservations are released after cancellation is completed.
- Shipment deducts on-hand stock and releases the corresponding reservation.
- Sellers ship an entire StoreOrder in one shipment; partial shipments are not supported.

## 7. Reviews

### BR-012: Product Reviews
- Buyers can review products they have purchased.
- Reviews must belong to the relevant product and user.
- Review validation must be enforced.

## 8. Administration

### BR-013: Platform Administration
- Administrators can manage users.
- Administrators can manage stores.
- Administrators can manage products.
- Administrators can monitor marketplace activities.
- Authorized administrators may intervene in cancellation requests.
- Administrators may resolve delivery exceptions.
- Administrator intervention and delivery-exception resolution are approved business capabilities. Exact administrator roles, permissions, and operational workflows remain unresolved.
- Administrators must not bypass the lifetime one-store-per-user rule.
- Administrators must not transfer store ownership.
- Normal administrator store closure must suspend, not permanently delete, the store.
- Administrators can view inventory quantities, stock movement history, and inventory alerts across all stores.
- Administrators cannot directly adjust seller inventory.

**Acceptance criteria**
- An administrator cannot create or assign a second store to a user who already owns or previously created a store.
- An administrator cannot change a store's owner through normal marketplace operations.
- Administrator suspension retains the store record and historical order information.

## 9. Security Requirements

- Use ASP.NET Core Identity.
- Enforce authorization on protected operations.
- Verify store ownership on the server.
- Validate all incoming requests.
- Never trust client-supplied ownership identifiers.
- Protect sensitive user information.
- Prevent unauthorized access to orders and products.

### Project-wide Japanese Language and Naming Policy

#### Approved

Marketplace application-specific identifiers and customer-facing content must use Japanese.

This includes C# variables, classes, interfaces, methods, functions, properties, parameters, enums and enum members, code comments and XML documentation, controllers, ViewModels, application resources, UI labels, buttons, navigation, validation messages and notifications, and application database object names.

Actual Japanese identifiers must be used where technically supported. English identifiers accompanied only by Japanese comments do not satisfy this requirement.

Existing solution, project and assembly names such as `Marketplace.Domain` remain English unless a separate decision approves a change.

C# keywords, .NET and framework APIs, third-party package names, protocol-defined identifiers and externally mandated technical names retain their required original spelling.

Communication with ChatGPT and project explanations/review reports remain in English, while customer-facing application content remains Japanese.

#### Proposed

- Use canonical Japanese terminology consistently across application identifiers, resources and database objects.
- Review EF Core mappings and external-system/serialization contracts for Japanese application names.
## 10. Initial Development Scope

The initial development version will include:

1. Authentication and user management.
2. Store creation and management.
3. Product management.
4. Product browsing.
5. Shopping cart.
6. Order management.
7. Basic administration.

Payment gateway integration, shipping integration, notifications, and advanced analytics will be planned as later features.

## 11. Business Constraints

- One user = maximum one store during the user's lifetime.
- Store suspension does not allow creation of another store.
- Store closure means suspension.
- Store ownership cannot be transferred.
- A suspended store retains its historical order information.
- One account = buyer and seller capabilities.
- One store = one owner.
- One product = one store.
- One order = one buyer.
- One order may contain products from multiple stores.
- Store owners can manage only their own products and store-specific order items.

## 12. Inventory Management

### BR-014: Inventory Management
- Available Stock = On-hand Stock - Reserved Stock.
- Sellers enter total physical stock as on-hand stock.
- Reserved stock is managed by the system.
- Sellers cannot directly manipulate reserved stock.
- Sellers can increase or decrease stock for products or variants belonging to their own store.
- Every manual adjustment must record previous quantity, quantity change, reason, responsible user, and timestamp.
- Stock cannot become negative.
- On-hand stock cannot be reduced below reserved stock.
- Sellers may reduce on-hand stock to exactly the reserved quantity.
- Stock adjustments are permitted while reservations exist if reserved quantity remains protected.
- Stock adjustments and shipment deductions are concurrency-safe.
- Inventory supports decimal quantities with up to three decimal places.
- Three decimal places apply to stock, reservations, available quantities, and adjustments. Cart and order quantities are whole units; reservation and shipment movement quantities reflect those integers.
- Predefined units include kg, g, litre, ml, metre, cm, and piece. Sellers cannot use custom units.
- All variants of a product use the same unit.
- Once a product has been used in an order, its unit cannot be changed.
- The system maintains complete, immutable stock movement history for initial stock creation, manual adjustments, reservations, reservation releases, and shipment deductions.
- Stock movement history records product or variant, previous and resulting quantities, quantity changed, movement type, reason, related order where applicable, responsible user, and timestamp.
- Stock movement history cannot be edited or deleted.
- Corrections must be recorded as new stock adjustments.
- Sellers can configure low-stock thresholds for each product or variant.
- Low-stock alerts are based on available stock and occur when available stock reaches or falls below the configured threshold.
- Out-of-stock means available stock reaches zero.
- Low-stock and out-of-stock alerts are distinct.
- Alerts appear in the seller dashboard only in the initial version.
- Email alerts are not sent in the initial version.
- Generate an alert when stock first enters a condition.
- Do not generate an alert for every subsequent stock change while the condition persists.
- Reset the condition after stock recovers above the threshold.
- Generate a new alert if the condition occurs again.
- Sellers can dismiss alerts.
- Dismissing an alert does not change stock or availability.
- Dismissed alerts remain in alert history.
- Sellers can access only inventory information belonging to their own stores.
- Sellers can export inventory reports for their own stores.
- Administrators can export inventory reports across all stores.
- CSV and XLSX exports are supported for current inventory and stock movement history.
- Export operations must respect role permissions and store ownership.

**Acceptance criteria**
- A simple product uses product-level price and inventory.
- A variant product uses variant-level prices and independent variant inventory.
- All variants of one product use the same unit.
- Sellers cannot reduce on-hand stock below reserved stock and may reduce it exactly to reserved stock.
- Rejected StoreOrders release reservations.
- Completed cancellations release reservations; cancellation requests alone do not.
- Shipment deducts on-hand stock and releases the corresponding reservation.
- Stock movements are recorded and cannot be edited or deleted.
- Alert entry, persistence, dismissal, recovery, reset, and re-entry follow the approved rules.
- Unauthorized store inventory access and exports are rejected.

## 13. Buyer and Seller Experience

The following requirements supplement the supplied business requirements based on the user's request for a complete buying and selling experience.

### BR-015: Marketplace Dashboard and Seller Profile
- A signed-in user has one marketplace dashboard that presents both buyer and seller activity for the same account.
- Buyer dashboard information includes recent orders, order status, and clear paths to order history, the cart, and product browsing.
- Seller dashboard information includes the user's store, active listings, available inventory, sales, and StoreOrders that need action.
- A user can view a public seller profile before buying. It identifies the seller/store and lists only active products with available stock.
- Product browsing, product details, cart review, checkout, and order confirmation identify the seller for each product.
- Public seller profiles must not expose private account information such as login credentials or private contact data.
- Dashboard data and seller management actions are limited to the signed-in user's own buyer and seller records.

**Acceptance criteria**
- A buyer can identify the seller before placing an order and can open the seller's public profile.
- A seller can reach listing and StoreOrder management from the dashboard.
- A user can use buyer and seller capabilities without creating a second account.
- An unauthenticated visitor can browse available products and public seller profiles but cannot access private dashboard data.
