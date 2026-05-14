# ArggonStores - Diagramas

## 1. Diagrama C4 (Contexto)

```mermaid
C4Context
    title Sistema ArggonStores - Contexto

    Person(customer, "Cliente", "Compra productos en tienda online o punto de venta")
    Person(cashier, "Cajero", "Procesa ventas en el POS")
    Person(manager, "Gerente", "Administra tienda, inventario y reportes")
    Person(storeAdmin, "Administrador", "Gestiona múltiples tiendas")

    System_Ext(marketplace, "Marketplace", "Portal público de tiendas", "Busca y explora tiendas")
    System_Ext(ecommerceWeb, "Tienda Online", "Aplicación Blazor WASM", "Carrito, checkout, seguimiento de pedido")
    System_Ext(posApp, "Sistema POS", "Aplicación Blazor WASM", "Punto de venta para cajeros")

    System_Boundary(stores, "ArggonStores API") {
        System(api, "Web API", ".NET 8 REST API", "Gestiona productos, ventas, inventario, autenticación")
        SystemDb(db, "PostgreSQL", "Base de datos", "Almacena tiendas, productos, ventas, usuarios")
    }

    System_Ext(mercadoPago, "MercadoPago", "Pasarela de pago", "Procesa pagos con tarjeta y otros métodos")
    System_Ext(emailService, "Email Provider", "Servicio SMTP", "Envía confirmaciones de pedido")

    Rel(customer, marketplace, "Explora tiendas")
    Rel(customer, ecommerceWeb, "Compra productos")
    Rel(cashier, posApp, "Procesa ventas")
    Rel(manager, posApp, "Gestiona inventario y reportes")
    Rel(storeAdmin, posApp, "Administra tiendas")

    Rel(ecommerceWeb, api, "Llama endpoints /api/storefront", "HTTPS")
    Rel(posApp, api, "Llama endpoints /api/sales, /api/products", "HTTPS")
    Rel(marketplace, api, "Busca tiendas y productos", "HTTPS")

    Rel(api, db, "Lee/escribe datos", "ADO.NET/EF Core")
    Rel(api, mercadoPago, "Crea preferencias de pago, webhooks", "HTTPS")
    Rel(api, emailService, "Envía notificaciones", "SMTP")
```

---

## 2. Diagrama de Entidad-Relación (ER)

```mermaid
erDiagram
    STORE ||--o{ USER : "tiene"
    STORE ||--o{ STORE_PRODUCT : "vende"
    STORE ||--o{ STORE_INVENTORY : "almacena"
    STORE ||--o{ STORE_PRODUCT_PRICE : "define precios"
    STORE ||--o{ ECOMMERCE_CART : "pertenece"
    STORE ||--o{ ECOMMERCE_ORDER : "pertenece"
    STORE ||--o{ SALE : "registra"
    STORE ||--o{ STOCK_MOVEMENT : "registra"

    CATEGORY ||--o{ PRODUCT : "clasifica"
    CATEGORY ||--o{ CATEGORY : "subcategoría"

    PRODUCT ||--o{ STORE_PRODUCT : "asignado a"
    PRODUCT ||--o{ STORE_INVENTORY : "inventariado"
    PRODUCT ||--o{ STORE_PRODUCT_PRICE : "precificado"
    PRODUCT ||--o{ STOCK_MOVEMENT : "movido"
    PRODUCT ||--o{ SALE_ITEM : "vendido"
    PRODUCT ||--o{ ECOMMERCE_CART_ITEM : "en carrito"
    PRODUCT ||--o{ ECOMMERCE_ORDER_ITEM : "en pedido"

    USER ||--o{ SALE : "registra"
    USER ||--o{ STOCK_MOVEMENT : "autoriza"
    USER ||--o{ PRODUCT_PRICE_HISTORY : "cambia precio"

    SALE ||--|{ SALE_ITEM : "contiene"

    ECOMMERCE_CART ||--|{ ECOMMERCE_CART_ITEM : "contiene"
    ECOMMERCE_CART ||--o| ECOMMERCE_ORDER : "convierte a"

    ECOMMERCE_ORDER ||--|{ ECOMMERCE_ORDER_ITEM : "contiene"
    ECOMMERCE_ORDER ||--|{ PAYMENT_TRANSACTION : "registra pagos"

    STORE {
        uuid Id PK
        string Name
        string Address
        string Subdomain UK
        string Phone
        string Email
        bool IsActive
        timestamp CreatedAt
        timestamp UpdatedAt
    }

    USER {
        uuid Id PK
        string Username UK
        string PasswordHash
        string FullName
        int Role
        uuid StoreId FK
        bool IsActive
        timestamp CreatedAt
    }

    CATEGORY {
        uuid Id PK
        string Name
        uuid ParentCategoryId FK
    }

    PRODUCT {
        uuid Id PK
        string Barcode UK
        string Name
        string Description
        decimal Price
        int UnitType
        decimal TaxRate
        uuid CategoryId FK
        bool IsActive
        timestamp CreatedAt
        timestamp UpdatedAt
    }

    STORE_PRODUCT {
        uuid Id PK
        uuid StoreId FK
        uuid ProductId FK
        bool IsActive
        timestamp AddedAt
    }

    STORE_INVENTORY {
        uuid Id PK
        uuid StoreId FK
        uuid ProductId FK
        decimal Stock
        int MinStock
        timestamp UpdatedAt
        byte[] RowVersion
    }

    STORE_PRODUCT_PRICE {
        uuid Id PK
        uuid StoreId FK
        uuid ProductId FK
        decimal Price
        timestamp UpdatedAt
    }

    SALE {
        uuid Id PK
        uuid StoreId FK
        uuid ExternalId UK
        string ReceiptNumber
        uuid CashierId FK
        decimal SubTotal
        decimal TaxTotal
        decimal Total
        decimal CashTendered
        decimal ChangeGiven
        int Status
        timestamp CreatedAt
    }

    SALE_ITEM {
        uuid Id PK
        uuid SaleId FK
        uuid ProductId FK
        string ProductName
        string Barcode
        decimal UnitPrice
        decimal Quantity
        decimal TaxRate
        decimal LineTotal
        decimal Weight
    }

    ECOMMERCE_CART {
        uuid Id PK
        uuid StoreId FK
        string CustomerEmail
        decimal SubTotal
        decimal TaxTotal
        decimal Total
        timestamp CreatedAt
        timestamp UpdatedAt
    }

    ECOMMERCE_CART_ITEM {
        uuid Id PK
        uuid EcommerceCartId FK
        uuid ProductId FK
        string ProductName
        string Barcode
        decimal UnitPrice
        decimal Quantity
        decimal TaxRate
        decimal LineSubTotal
        decimal LineTaxTotal
        decimal LineTotal
    }

    ECOMMERCE_ORDER {
        uuid Id PK
        uuid StoreId FK
        uuid SourceCartId UK
        string CustomerName
        string CustomerEmail
        string CustomerPhone
        int FulfillmentMethod
        string ShippingAddressLine1
        string City
        string StateOrProvince
        string PostalCode
        string Notes
        string OrderToken
        decimal SubTotal
        decimal TaxTotal
        decimal Total
        int Status
        int PaymentStatus
        timestamp CreatedAt
        timestamp UpdatedAt
        timestamp PaidAt
    }

    ECOMMERCE_ORDER_ITEM {
        uuid Id PK
        uuid EcommerceOrderId FK
        uuid ProductId FK
        string ProductName
        string Barcode
        decimal UnitPrice
        decimal Quantity
        decimal TaxRate
        decimal LineSubTotal
        decimal LineTaxTotal
        decimal LineTotal
    }

    PAYMENT_TRANSACTION {
        uuid Id PK
        uuid EcommerceOrderId FK
        string Provider
        string ProviderReference
        string ProviderInitPoint
        decimal Amount
        int Status
        timestamp CreatedAt
        timestamp CompletedAt
    }

    STOCK_MOVEMENT {
        uuid Id PK
        uuid ProductId FK
        uuid StoreId FK
        decimal Quantity
        int Type
        timestamp CreatedAt
        uuid UserId FK
        string Notes
    }

    PRODUCT_PRICE_HISTORY {
        uuid Id PK
        uuid ProductId FK
        uuid StoreId FK
        decimal Price
        timestamp ChangedAt
        uuid ChangedByUserId FK
    }
```

---

## 3. User Journey - Flujo de Compra Online

```mermaid
journey
    title Flujo de Compra Online - Cliente

    section Descubrimiento
       Visitante busca tienda: 5: Cliente
      Explora catálogo de productos: 4: Cliente, Marketplace
      Ve detalles de producto: 4: Cliente

    section Carrito
      Agrega producto al carrito: 5: Cliente, EcommerceWeb
      Modifica cantidades: 4: Cliente, EcommerceWeb
      Revisa total del carrito: 4: Cliente

    section Checkout
      Ingresa datos de contacto: 5: Cliente, EcommerceWeb
      Selecciona método de entrega: 4: Cliente
      Selecciona método de pago: 4: Cliente, MercadoPago
      Confirma pedido: 3: Cliente

    section Pago
      Redirige a MercadoPago: 5: MercadoPago
      Completa pago: 5: Cliente, MercadoPago
      Recibe confirmación: 5: EmailService

    section Post-Compra
      Recibe email de confirmación: 5: Cliente, EmailService
      Consulta estado del pedido: 4: Cliente, EcommerceWeb
      Recibe pedido: 5: Cliente
```

---

## 4. User Journey - Flujo POS (Cajero)

```mermaid
journey
    title Flujo de Venta POS - Cajero/Gerente

    section Autenticación
      Inicia sesión: 5: Cajero, PosApp
      Selecciona tienda: 4: Cajero

    section Venta
      Busca producto por código: 5: Cajero
      Agrega producto a venta: 5: PosApp
      Ajusta cantidades: 4: Cajero
      Aplica descuentos: 3: Cajero
      Procesa pago en efectivo: 5: PosApp
      Imprime ticket: 5: PosApp

    section Gestión (Gerente)
      Consulta inventario: 4: Gerente, PosApp
      Registra movimiento de stock: 4: Gerente
      Consulta historial de ventas: 4: Gerente
      Genera reporte diario: 3: Gerente
```

---

## 5. Diagrama de Arquitectura de Contenedores (C4 Level 2)

```mermaid
C4Container
    title ArggonStores - Arquitectura de Contenedores

    Container_Boundary(api, "API Layer") {
        Container(apiCore, "Web API", ".NET 8", "REST API - Controladores, Autenticación JWT, Webhooks")
        Container(authService, "AuthService", ".NET 8", "Login, validación JWT")
        Container(productService, "ProductService", ".NET 8", "Gestión de productos")
        Container(saleService, "SaleService", ".NET 8", "Procesamiento de ventas POS")
        Container(orderService, "OrderService", ".NET 8", "Pedidos ecommerce")
        Container(paymentService, "PaymentService", ".NET 8", "Integración MercadoPago")
    }

    Container_Boundary(app, "Application Layer") {
        Container(services, "Application Services", ".NET 8", "Lógica de negocio, DTOs")
    }

    Container_Boundary(domain, "Domain Layer") {
        Container(entities, "Domain Entities", ".NET 8", "Store, Product, Sale, User, Category, Order")
        Container(enums, "Enums", ".NET 8", "SaleStatus, PaymentStatus, UserRole, UnitType")
    }

    Container_Boundary(infrastructure, "Infrastructure") {
        ContainerDb(dbContext, "PosDbContext", "EF Core", "PostgreSQL - Migrations, Seed")
        ContainerDb(db, "PostgreSQL", "Database", "Datos de tiendas, ventas, inventario")
    }

    Container(blazorWeb, "Blazor WASM", "Blazor WebAssembly", "POS y Tienda Online")
    Container_Boundary(ext, "External Services") {
        ContainerDb(mp, "MercadoPago API", "External", "Pasarela de pago")
    }

    Rel(blazorWeb, apiCore, "HTTP REST", "JWT Auth")
    Rel(apiCore, authService, "Internal")
    Rel(apiCore, productService, "Internal")
    Rel(apiCore, saleService, "Internal")
    Rel(apiCore, orderService, "Internal")
    Rel(apiCore, paymentService, "Internal")

    Rel(apiCore, services, "Uses")
    Rel(services, entities, "References")
    Rel(services, enums, "References")

    Rel(apiCore, dbContext, "EF Core")
    Rel(dbContext, db, "PostgreSQL")

    Rel(paymentService, mp, "HTTPS API")
```

---

## 6. Diagrama de Secuencia - Crear Pedido Ecommerce

```mermaid
sequenceDiagram
    participant Client as Cliente (Blazor)
    participant API as StorefrontController
    participant CartSvc as CartService
    participant OrderSvc as OrderService
    participant PaySvc as PaymentService
    participant DB as PosDbContext
    participant MP as MercadoPago

    Note over Client,MP: Flujo: Crear carrito → Crear orden → Pagar con MercadoPago

    Client->>API: POST /api/storefront/carts {items}
    API->>CartSvc: UpsertCartAsync()
    CartSvc->>DB: CreateOrUpdate Cart
    DB-->>CartSvc: Cart + Items
    CartSvc-->>API: CartResponse
    API-->>Client: 201 Created Cart

    Client->>API: POST /api/storefront/orders {cartId, customer}
    API->>OrderSvc: CreateOrderAsync()
    OrderSvc->>DB: Get Cart by ID
    DB-->>OrderSvc: EcommerceCart
    OrderSvc->>DB: Create EcommerceOrder + OrderItems
    OrderSvc->>OrderSvc: Clear Cart Items
    OrderSvc-->>API: OrderResponse
    API-->>Client: 201 Created Order

    Client->>API: POST /api/storefront/orders/{id}/payment-preference
    API->>PaySvc: CreatePaymentPreferenceAsync()
    PaySvc->>MP: Create Preference
    MP-->>PaySvc: init_point, preference_id
    PaySvc->>DB: Create PaymentTransaction (pending)
    PaySvc-->>API: {init_point, public_key}
    API-->>Client: 200 Redirect URL

    MP->>API: POST /api/webhooks/mercadopago (webhook)
    API->>PaySvc: ProcessWebhookAsync()
    PaySvc->>DB: Update PaymentTransaction (approved)
    PaySvc->>OrderSvc: UpdateOrderPaymentStatus()
    OrderSvc->>DB: Update EcommerceOrder (Paid)
    PaySvc-->>API: 200 OK
```

---

## 7. Diagrama de Secuencia - Venta POS

```mermaid
sequenceDiagram
    participant Cashier as Cajero (Blazor POS)
    participant API as SalesController
    participant SaleSvc as SaleService
    participant InvSvc as StoreInventoryService
    participant DB as PosDbContext

    Cashier->>API: POST /api/sales {items, payment}
    API->>SaleSvc: CreateSaleAsync()
    SaleSvc->>InvSvc: ValidateStock()
    InvSvc->>DB: Check StoreInventory
    alt Stock disponible
        DB-->>InvSvc: Stock OK
        InvSvc-->>SaleSvc: OK
        SaleSvc->>DB: Create Sale + SaleItems
        SaleSvc->>DB: Update StoreInventory.Stock
        SaleSvc->>SaleSvc: Create StockMovements
        SaleSvc-->>API: SaleResponse (201)
        API-->>Cashier: 201 Ticket generado
    else Stock insuficiente
        InvSvc-->>SaleSvc: Exception
        SaleSvc-->>API: 400 BadRequest
        API-->>Cashier: "Stock insuficiente"
    end
```

---

## 8. Diagrama de Flujo de Estados - Pedido Ecommerce

```mermaid
stateDiagram-v2
    [*] --> Pending: Create Order

    Pending --> AwaitingPayment: Order Created

    state AwaitingPayment {
        [*] --> Pending
        Pending --> Paid: MercadoPago webhook (approved)
        Pending --> Cancelled: Timeout (30 min)
        Pending --> Failed: Payment declined
    }

    AwaitingPayment --> Paid: Payment approved
    AwaitingPayment --> Cancelled: Customer cancels

    Paid --> Processing: Manual/System start

    Processing --> ReadyForPickup: Fulfillment = Pickup
    Processing --> Shipped: Fulfillment = Delivery

    ReadyForPickup --> Collected: Customer picks up
    Shipped --> Delivered: Carrier confirms

    Collected --> [*]
    Delivered --> [*]

    Cancelled --> [*]
    Failed --> [*]
```
