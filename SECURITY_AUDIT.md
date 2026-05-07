# Security Audit - ArggonStores

**Date:** 2026-05-07  
**Scope:** Data leak issues, credentials, information disclosure

---

## 🔴 CRITICAL (5)

| # | Issue | Location | Details |
|---|-------|----------|---------|
| 1 | MercadoPago Access Token | `appsettings.json:4`, `.env:11` |
| 2 | DB Password | `appsettings.Development.json:9`, `.env:4`, `.env.example:15`, `PosDbContextFactory.cs:12` |
| 3 | JWT Secret | `appsettings.Development.json:12`, `appsettings.Testing.json:6`, `.env:7`, `.env.example:18` |
| 4 | Seeded Credentials | `DataSeeder.cs:57,68` - `manager1/cashier1:Test123!` |
| 5 | Hardcoded Connection | `PosDbContextFactory.cs:12` |

## 🔴 HIGH (4)

| # | Issue | Location | Details |
|---|-------|----------|---------|
| 6 | Query-String Token Leak | `StorefrontController:GetOrderStatus` - token in URL |
| 7 | Query-String Email Leak | `StorefrontController:CreatePaymentPreference` - email in URL query |
| 8 | PII - Order | `EcommerceOrderDto` via anonymous endpoint |
| 9 | PII - Cart | `EcommerceCartDto.CustomerEmail` via anonymous `GetCartById` |

## 🟡 MEDIUM (1)

| # | Issue | Details |
|---|--------|---------|
| 10 | Missing Validation Attributes - DTOs lack `[Required]`, `[StringLength]`, `[EmailAddress]` |

## ✅ SECURE

- Password hashing (BCrypt)
- SQL Injection (parameterized)
- Authorization on sensitive endpoints
- JWT HMAC-SHA256
- XSS (no eval() found)