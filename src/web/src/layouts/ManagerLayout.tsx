import { Link, Outlet, useLocation } from "react-router-dom";
import { useAuth } from "../context/AuthContext";
import { useMyStore } from "../hooks/useMyStore";

interface NavItem {
    icon: string;
    label: string;
    to?: string;
    disabled?: boolean;
}

const NAV_ITEMS: NavItem[] = [
    { icon: "dashboard", label: "Panel", to: "/inventory" },
    { icon: "inventory_2", label: "Inventario", to: "/inventory/products" },
    { icon: "receipt_long", label: "Pedidos", to: "/inventory/orders" },
    { icon: "point_of_sale", label: "Ventas", to: "/inventory/sales-history" },
    { icon: "group", label: "Clientes", disabled: true },
    { icon: "bar_chart", label: "Reportes", disabled: true },
];

export function ManagerLayout() {
    const { user, logout, storeId } = useAuth();
    const { data: store } = useMyStore(storeId);
    const location = useLocation();
    const activeLabel =
        NAV_ITEMS.filter(
            (i): i is NavItem & { to: string } =>
                !!i.to && location.pathname.startsWith(i.to),
        ).sort((a, b) => b.to.length - a.to.length)[0]?.label ?? "";

    return (
        <div id="layout-manager" className="flex flex-col h-screen bg-surface overflow-hidden">
            {/* Header */}
            <header className="h-16 bg-chrome-dark flex items-center justify-between px-6 shrink-0 z-10">
                <div className="flex items-center gap-3">
                    <div className="w-8 h-8 bg-primary rounded flex items-center justify-center text-white">
                        <span className="material-symbols-outlined text-xl">
                            store
                        </span>
                    </div>
                    <span className="text-xl font-extrabold text-white tracking-tight font-headline">
                        ArggonStores Manager
                    </span>
                </div>
                <div className="flex items-center gap-3">
                    {store?.subdomain && (
                        <Link
                            to={`/marketplace/stores/${store.subdomain}`}
                            className="hidden rounded-full border border-white/15 px-3 py-2 text-xs font-semibold uppercase tracking-[0.18em] text-slate-200 transition-colors hover:bg-white/10 sm:inline-flex"
                        >
                            Ver Tienda
                        </Link>
                    )}
                    <Link
                        to="/"
                        className="hidden rounded-full border border-white/15 px-3 py-2 text-xs font-semibold uppercase tracking-[0.18em] text-slate-200 transition-colors hover:bg-white/10 sm:inline-flex"
                    >
                        Ver POS
                    </Link>
                    <div className="hidden sm:block text-right">
                        <p className="text-xs font-bold text-white">
                            {user?.fullName ?? user?.username ?? ""}
                        </p>
                        <p className="text-[10px] text-slate-400">
                            Gerente de Tienda
                        </p>
                    </div>
                    <button
                        onClick={logout}
                        className="p-2 rounded-full hover:bg-chrome-dark-hover text-white transition-colors"
                        title="Cerrar Sesión"
                        type="button"
                    >
                        <span className="material-symbols-outlined text-[22px]">
                            account_circle
                        </span>
                    </button>
                </div>
            </header>

            {/* Body: sidebar + main */}
            <div className="flex flex-1 overflow-hidden">
                {/* Desktop Sidebar */}
                <aside className="hidden md:flex flex-col w-64 bg-chrome-light border-r border-surface-container shrink-0 overflow-y-auto">
                    {/* Nav items */}
                    <nav className="flex-1 space-y-1 px-3 py-4">
                        {NAV_ITEMS.map((item) => {
                            if (item.label === activeLabel && item.to) {
                                return (
                                    <Link
                                        key={item.label}
                                        to={item.to}
                                        className="flex items-center gap-3 px-4 py-3 rounded-lg bg-primary/10 text-primary font-semibold"
                                    >
                                        <span
                                            className="material-symbols-outlined"
                                            style={{
                                                fontVariationSettings:
                                                    '"FILL" 1',
                                            }}
                                        >
                                            {item.icon}
                                        </span>
                                        <span>{item.label}</span>
                                    </Link>
                                );
                            }

                            if (
                                !item.disabled &&
                                item.to &&
                                item.label !== activeLabel
                            ) {
                                return (
                                    <Link
                                        key={item.label}
                                        to={item.to}
                                        className="flex items-center gap-3 px-4 py-3 rounded-lg text-on-surface-variant hover:bg-surface-container transition-colors"
                                    >
                                        <span className="material-symbols-outlined">
                                            {item.icon}
                                        </span>
                                        <span>{item.label}</span>
                                    </Link>
                                );
                            }

                            return (
                                <div
                                    key={item.label}
                                    className="flex items-center gap-3 px-4 py-3 text-on-surface-variant/50 cursor-not-allowed rounded-lg"
                                >
                                    <span className="material-symbols-outlined">
                                        {item.icon}
                                    </span>
                                    <span>{item.label}</span>
                                </div>
                            );
                        })}
                    </nav>

                    {/* User info at bottom */}
                    <div className="p-4 border-t border-surface-container">
                        <div className="flex items-center gap-3">
                            <div className="w-8 h-8 rounded-full bg-primary/10 flex items-center justify-center">
                                <span className="material-symbols-outlined text-primary text-[18px]">
                                    account_circle
                                </span>
                            </div>
                            <div className="min-w-0 flex-1">
                                <p className="text-sm font-semibold text-on-surface truncate">
                                    {user?.username ?? ""}
                                </p>
                                <span className="inline-block mt-0.5 px-1.5 py-0.5 text-[10px] font-bold text-primary bg-primary/10 rounded-full">
                                    Gerente
                                </span>
                            </div>
                        </div>
                    </div>
                </aside>

                {/* Main content */}
                <main className="flex-1 bg-surface overflow-auto pb-16 md:pb-0">
                    <Outlet />
                </main>
            </div>

            {/* Mobile Bottom Nav */}
            <nav className="flex md:hidden fixed bottom-0 left-0 right-0 bg-chrome-dark border-t border-slate-800 z-20">
                {NAV_ITEMS.map((item) => {
                    if (item.label === activeLabel && item.to) {
                        return (
                            <Link
                                key={item.label}
                                to={item.to}
                                className="flex-1 flex flex-col items-center gap-0.5 py-2 text-primary"
                            >
                                <span
                                    className="material-symbols-outlined text-[22px]"
                                    style={{
                                        fontVariationSettings: '"FILL" 1',
                                    }}
                                >
                                    {item.icon}
                                </span>
                                <span className="text-[10px] font-semibold">
                                    {item.label}
                                </span>
                            </Link>
                        );
                    }

                    if (
                        !item.disabled &&
                        item.to &&
                        item.label !== activeLabel
                    ) {
                        return (
                            <Link
                                key={item.label}
                                to={item.to}
                                className="flex-1 flex flex-col items-center gap-0.5 py-2 text-on-surface-variant hover:text-primary transition-colors"
                            >
                                <span className="material-symbols-outlined text-[22px]">
                                    {item.icon}
                                </span>
                                <span className="text-[10px]">
                                    {item.label}
                                </span>
                            </Link>
                        );
                    }

                    return (
                        <div
                            key={item.label}
                            className="flex-1 flex flex-col items-center gap-0.5 py-2 text-slate-600 cursor-not-allowed"
                        >
                            <span className="material-symbols-outlined text-[22px]">
                                {item.icon}
                            </span>
                            <span className="text-[10px]">{item.label}</span>
                        </div>
                    );
                })}
            </nav>
        </div>
    );
}

export default ManagerLayout;
