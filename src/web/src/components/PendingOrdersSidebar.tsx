import { useState } from "react";
import { useOrders, useUpdateOrderStatus } from "../hooks/useOrders";
import { useSaleByExternalId } from "../hooks/useSaleByExternalId";
import type { CreateSaleResponse } from "../types/sale";
import { formatMoney } from "../utils/money";
import { Receipt } from "./Receipt";
import { OrderDetailModal } from "./OrderDetailModal";

function SidebarSaleReceiptModal({
	orderId,
	onClose,
}: {
	orderId: string;
	onClose: () => void;
}) {
	const { data: sale, isLoading, error } = useSaleByExternalId(orderId);

	if (isLoading) {
		return (
			<div className="fixed inset-0 z-50 bg-black/40 flex items-center justify-center">
				<div className="bg-surface-container-lowest rounded-xl p-8 text-center">
					<span className="material-symbols-outlined text-4xl text-on-surface-variant animate-spin">
						progress_activity
					</span>
					<p className="mt-2 text-on-surface-variant">Cargando recibo...</p>
				</div>
			</div>
		);
	}

	if (error || !sale) {
		return (
			<div className="fixed inset-0 z-50 bg-black/40 flex items-center justify-center">
				<div className="bg-surface-container-lowest rounded-xl p-8 text-center max-w-sm">
					<span className="material-symbols-outlined text-4xl text-error mb-2 block">
						error
					</span>
					<p className="text-error font-medium">No se encontró el recibo</p>
					<p className="text-sm text-on-surface-variant mt-1">
						El recibo puede no existir aún. Intenta más tarde.
					</p>
					<button
						onClick={onClose}
						className="mt-4 px-4 py-2 rounded-lg bg-primary text-on-primary font-medium"
						type="button"
					>
						Cerrar
					</button>
				</div>
			</div>
		);
	}

	return <Receipt sale={sale as CreateSaleResponse} onNewSale={onClose} />;
}

export function PendingOrdersSidebar() {
	const {
		data: pendingData,
		isLoading: isLoadingPending,
		isError: isErrorPending,
	} = useOrders({
		status: "PendingPayment",
		pageSize: 10,
	});

	const {
		data: paidData,
		isLoading: isLoadingPaid,
		isError: isErrorPaid,
	} = useOrders({
		status: "Paid",
		pageSize: 10,
	});

	const isLoading = isLoadingPending || isLoadingPaid;
	const isError = isErrorPending || isErrorPaid;

	const orders = [...(pendingData?.items || []), ...(paidData?.items || [])]
		.sort(
			(a, b) =>
				new Date(b.createdAt).getTime() - new Date(a.createdAt).getTime(),
		)
		.slice(0, 10);

	const updateStatus = useUpdateOrderStatus();
	const [confirmingAction, setConfirmingAction] = useState<{
		id: string;
		action: "Paid" | "Fulfilled" | "Cancelled";
	} | null>(null);
	const [selectedOrderIdForReceipt, setSelectedOrderIdForReceipt] = useState<
		string | null
	>(null);
	const [showReceiptModal, setShowReceiptModal] = useState(false);
	const [selectedOrderIdForDetail, setSelectedOrderIdForDetail] = useState<
		string | null
	>(null);
	const [showDetailModal, setShowDetailModal] = useState(false);

	const handleAction = async (
		orderId: string,
		status: "Paid" | "Fulfilled" | "Cancelled",
	) => {
		try {
			await updateStatus.mutateAsync({ id: orderId, status });
			setConfirmingAction(null);
		} catch (err) {
			alert(
				`Error al actualizar pedido: ${err instanceof Error ? err.message : "Error desconocido"}`,
			);
		}
	};

	const getStatusBadge = (status: string) => {
		const styles: Record<string, string> = {
			PendingPayment: "bg-amber-100 text-amber-800",
			Paid: "bg-green-100 text-green-800",
		};
		return styles[status] || "bg-gray-100 text-gray-800";
	};

	return (
		<div id="pos-pending-orders-sidebar" className="flex flex-col h-full bg-chrome-light">
			<div className="p-4 border-b border-surface-container">
				<h2 className="text-sm font-bold text-on-surface flex items-center gap-2">
					<span className="material-symbols-outlined text-[18px]">
						receipt_long
					</span>
					Pedidos Online
				</h2>
			</div>

			<div className="flex-1 overflow-y-auto p-3 flex flex-col gap-3">
				{isLoading && (
					<div className="text-center py-4 text-sm text-on-surface-variant">
						Cargando...
					</div>
				)}
				{isError && (
					<div className="text-center py-4 text-sm text-error">
						Error al cargar
					</div>
				)}
				{!isLoading && !isError && orders.length === 0 && (
					<div className="text-center py-8 text-sm text-on-surface-variant">
						Sin pedidos pendientes
					</div>
				)}

				{orders.map((order) => (
					<div
						key={order.id}
						className="bg-surface rounded-lg border border-outline-variant/20 shadow-sm flex flex-col overflow-hidden"
					>
						<button
							className="w-full text-left p-3 pb-0 flex flex-col gap-2 hover:bg-surface-container/40 transition-colors"
							onClick={() => {
								setSelectedOrderIdForDetail(order.id);
								setShowDetailModal(true);
							}}
							type="button"
						>
							<div className="flex justify-between items-start">
								<div className="min-w-0 flex-1">
									<p
										className="text-sm font-semibold text-on-surface truncate"
										title={order.processedBy || order.customerName}
									>
										{order.processedBy || order.customerName}
									</p>
									{order.processedBy && (
										<p
											className="text-[11px] text-on-surface-variant truncate"
											title={order.customerName}
										>
											Cliente: {order.customerName}
										</p>
									)}
									<p className="text-xs text-on-surface-variant font-mono mt-0.5">
										#{order.id.slice(0, 8)}
									</p>
								</div>
								<div className="text-right shrink-0 ml-2">
									<p className="text-sm font-bold text-on-surface">
										{formatMoney(order.total)}
									</p>
								</div>
							</div>

							<div className="flex items-center justify-between mt-1">
								<span
									className={`inline-flex items-center px-2 py-0.5 rounded text-[10px] font-medium ${getStatusBadge(order.status)}`}
								>
									{order.status === "PendingPayment" ? "Pendiente" : "Pagado"}
								</span>
								<div className="flex items-center gap-2">
									<span className="text-[11px] text-primary font-medium">
										Ver Detalle
									</span>
									<span className="text-[10px] text-on-surface-variant">
										{new Date(
											order.processedBy ? order.updatedAt : order.createdAt,
										).toLocaleTimeString([], {
											hour: "2-digit",
											minute: "2-digit",
										})}
									</span>
								</div>
							</div>
						</button>

						<div className="p-3 pt-2 mt-2 border-t border-outline-variant/10 flex gap-2">
							{confirmingAction?.id === order.id ? (
								<div className="flex-1 flex items-center justify-between bg-surface-container-lowest rounded p-1">
									<span className="text-xs text-on-surface-variant px-1">
										¿Confirmar?
									</span>
									<div className="flex gap-1">
										<button
											className="px-2 py-1 rounded text-xs font-medium text-on-surface-variant hover:bg-surface-container transition-colors"
											onClick={() => setConfirmingAction(null)}
											disabled={updateStatus.isPending}
											type="button"
										>
											No
										</button>
										<button
											className="px-2 py-1 rounded text-xs font-medium bg-primary text-on-primary hover:bg-primary/90 transition-colors"
											onClick={() =>
												handleAction(order.id, confirmingAction.action)
											}
											disabled={updateStatus.isPending}
											type="button"
										>
											Sí
										</button>
									</div>
								</div>
							) : (
								<>
									{order.status === "PendingPayment" && (
										<button
											className="flex-1 py-1.5 rounded bg-green-100 text-green-700 hover:bg-green-200 text-xs font-medium transition-colors"
											onClick={() =>
												setConfirmingAction({ id: order.id, action: "Paid" })
											}
											type="button"
										>
											Pagar
										</button>
									)}
									{order.status === "Paid" && (
										<>
											<button
												className="flex-1 py-1.5 rounded bg-blue-100 text-blue-700 hover:bg-blue-200 text-xs font-medium transition-colors"
												onClick={() =>
													setConfirmingAction({
														id: order.id,
														action: "Fulfilled",
													})
												}
												type="button"
											>
												Entregar
											</button>
											<button
												className="flex-1 py-1.5 rounded bg-purple-100 text-purple-700 hover:bg-purple-200 text-xs font-medium transition-colors"
												onClick={() => {
													setSelectedOrderIdForReceipt(order.id);
													setShowReceiptModal(true);
												}}
												type="button"
												title="Imprimir recibo"
											>
												Imprimir Recibo
											</button>
										</>
									)}
									<button
										className="px-2 py-1.5 rounded bg-surface-container text-on-surface-variant hover:bg-red-100 hover:text-red-700 text-xs font-medium transition-colors flex items-center justify-center"
										onClick={() =>
											setConfirmingAction({ id: order.id, action: "Cancelled" })
										}
										title="Cancelar Pedido"
										type="button"
									>
										<span className="material-symbols-outlined text-[14px]">
											close
										</span>
									</button>
								</>
							)}
						</div>
					</div>
				))}
			</div>
			{showReceiptModal && selectedOrderIdForReceipt && (
				<SidebarSaleReceiptModal
					orderId={selectedOrderIdForReceipt}
					onClose={() => {
						setShowReceiptModal(false);
						setSelectedOrderIdForReceipt(null);
					}}
				/>
			)}
			{showDetailModal && selectedOrderIdForDetail && (
				<OrderDetailModal
					orderId={selectedOrderIdForDetail}
					isOpen={showDetailModal}
					onClose={() => {
						setShowDetailModal(false);
						setSelectedOrderIdForDetail(null);
					}}
					onMarkAsPaid={() => {
						if (!confirm("¿Marcar este pedido como pagado? Se descontará stock.")) return;
						handleAction(selectedOrderIdForDetail, "Paid");
					}}
					onMarkAsFulfilled={() => {
						if (!confirm("¿Marcar este pedido como entregado?")) return;
						handleAction(selectedOrderIdForDetail, "Fulfilled");
					}}
					onCancel={() => {
						if (!confirm("¿Cancelar este pedido?")) return;
						handleAction(selectedOrderIdForDetail, "Cancelled");
					}}
					onPrintReceipt={() => {
						setShowDetailModal(false);
						setSelectedOrderIdForDetail(null);
						setSelectedOrderIdForReceipt(selectedOrderIdForDetail);
						setShowReceiptModal(true);
					}}
					isUpdating={updateStatus.isPending}
				/>
			)}
		</div>
	);
}
