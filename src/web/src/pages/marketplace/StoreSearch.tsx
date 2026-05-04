import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import { SearchBar } from '../../components/marketplace/SearchBar';
import { type Store, StoreCard } from '../../components/marketplace/StoreCard';
import { publicApiClient } from '../../services/api';

interface SearchStoreResult {
	storeId: string;
	storeName: string;
	subdomain: string;
	stock: number;
	price: number;
	distance?: number;
}

interface ProductSearchResult {
	productId: string;
	productName: string;
	barcode?: string;
	price: number;
	unitType: string;
	stores: SearchStoreResult[];
}

export function StoreSearch() {
	const navigate = useNavigate();
	const [searchParams] = useSearchParams();
	const [searchQuery, setSearchQuery] = useState(searchParams.get("search") || "");
	const trimmedQuery = searchQuery.trim();
	const isSearching = trimmedQuery.length > 0;

	const {
		data: stores = [],
		isLoading: isLoadingStores,
		error: storesError,
	} = useQuery<Store[]>({
		queryKey: ["public-stores"],
		queryFn: () => publicApiClient.get<Store[]>("/public/stores"),
	});

	const {
		data: searchResults = [],
		isLoading: isLoadingSearch,
		error: searchError,
	} = useQuery<ProductSearchResult[]>({
		queryKey: ["marketplace-search", trimmedQuery],
		queryFn: () =>
			publicApiClient.get<ProductSearchResult[]>(
				`/marketplace/search?query=${encodeURIComponent(trimmedQuery)}`,
			),
		enabled: isSearching,
	});

	const activeStores = stores.filter((store) => store.isActive);
	const isLoading = isSearching ? isLoadingSearch : isLoadingStores;
	const error = isSearching ? searchError : storesError;

	return (
		<div id="page-store-search" className="min-h-screen bg-surface">
			<header className="bg-white border-b border-gray-200 sticky top-0 z-10">
				<div className="max-w-6xl mx-auto px-4 py-4">
					<button
						type="button"
						onClick={() => navigate("/marketplace")}
						className="flex items-center gap-2 text-on-surface-variant hover:text-on-surface mb-4"
					>
						<span className="material-symbols-outlined">arrow_back</span>
						Volver
					</button>
					<SearchBar
						initialValue={searchQuery}
						onSearch={setSearchQuery}
						placeholder="Buscar productos o tiendas..."
					/>
				</div>
			</header>

			<main className="max-w-6xl mx-auto px-4 py-8">
				<div className="mb-4">
					<p className="text-sm text-on-surface-variant">
						{isSearching
							? `${searchResults.length} ${searchResults.length === 1 ? "producto" : "productos"} encontrado${searchResults.length === 1 ? "" : "s"}`
							: `${activeStores.length} ${activeStores.length === 1 ? "tienda" : "tiendas"} encontrada${activeStores.length !== 1 ? "s" : ""}`}
					</p>
				</div>

				{isLoading ? (
					<div className="text-center py-8 text-on-surface-variant">
						Cargando...
					</div>
				) : error ? (
					<div className="text-center py-8 text-red-500">
						{isSearching
							? "Error al buscar productos"
							: "Error al cargar tiendas"}
					</div>
				) : isSearching && searchResults.length === 0 ? (
					<div className="text-center py-8 text-on-surface-variant">
						No se encontraron productos que coincidan con tu búsqueda
					</div>
				) : !isSearching && activeStores.length === 0 ? (
					<div className="text-center py-8 text-on-surface-variant">
						No hay tiendas disponibles
					</div>
				) : isSearching ? (
					<div className="space-y-6">
						{searchResults.map((result) => (
							<section
								key={result.productId}
								className="bg-white rounded-lg border border-gray-200 shadow-sm p-5"
							>
								<div className="mb-4">
									<h2 className="text-xl font-semibold text-on-surface">
										{result.productName}
									</h2>
									<div className="mt-1 flex flex-wrap gap-x-4 gap-y-1 text-sm text-on-surface-variant">
										<span>
											{result.stores.length}{" "}
											{result.stores.length === 1
												? "tienda disponible"
												: "tiendas disponibles"}
										</span>
										<span>Unidad: {result.unitType}</span>
										<span>Desde ${Math.min(...result.stores.map(s => s.price)).toFixed(2)}</span>
									</div>
								</div>

								<div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-4">
									{result.stores.map((store) => (
									<Link
										id={`mp-search-result-${result.productId}-${store.storeId}`}
										key={`${result.productId}-${store.storeId}`}
										to={`/marketplace/stores/${store.subdomain}`}
										className="block rounded-lg border border-gray-200 bg-surface-container-low p-4 hover:border-primary hover:shadow-sm transition-all"
									>
											<div className="flex items-start justify-between gap-3">
												<div>
													<h3 className="font-semibold text-on-surface">
														{store.storeName}
													</h3>
													<p className="mt-1 text-sm text-on-surface-variant">
														{store.subdomain}.arggonstores.com
													</p>
												</div>
												<span className="text-sm font-medium text-primary">
													Ver tienda →
												</span>
											</div>
													<div className="mt-3 space-y-1 text-sm text-on-surface-variant">
														<p>
															Precio:{" "}
															<span className="font-medium text-on-surface">
																${store.price.toFixed(2)}
															</span>
														</p>
														<p>
															Stock disponible:{" "}
															<span className="font-medium text-on-surface">
																{store.stock}
															</span>
														</p>
														{typeof store.distance === "number" && (
															<p>
																Distancia:{" "}
																<span className="font-medium text-on-surface">
																	{store.distance.toFixed(1)} km
																</span>
															</p>
														)}
													</div>
										</Link>
									))}
								</div>
							</section>
						))}
					</div>
				) : (
					<div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-4">
						{activeStores.map((store) => (
							<StoreCard key={store.id} store={store} />
						))}
					</div>
				)}
			</main>
		</div>
	);
}
