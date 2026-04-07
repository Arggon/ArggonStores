import { useCallback, useEffect, useRef, useState } from "react";
import { ApiError, apiClient } from "../services/api";
import {
	enqueue,
	getAllPending,
	getPendingCount,
	markError,
	markInFlight,
	markPending,
	markSynced,
} from "../services/syncQueue";
import type { CreateSaleRequest } from "../types/sale";
import { isNetworkError } from "../utils/errors";
import { useOnlineStatus } from "./useOnlineStatus";

function getErrorMessage(error: unknown) {
	if (error instanceof Error) {
		return error.message;
	}

	return "Unknown sync error";
}

function getErrorStatus(error: unknown): number | null {
	if (typeof ApiError !== "undefined" && error instanceof ApiError) {
		return error.status;
	}

	const message = getErrorMessage(error);
	const match = message.match(/\b(400|409|500)\b/);
	return match ? Number(match[1]) : null;
}

export function useSyncQueue() {
	const { isOnline } = useOnlineStatus();
	const [pendingCount, setPendingCount] = useState(0);
	const [isSyncing, setIsSyncing] = useState(false);
	const [lastSyncError, setLastSyncError] = useState<string | null>(null);
	const isProcessingRef = useRef(false);

	const refreshPendingCount = useCallback(async () => {
		setPendingCount(await getPendingCount());
	}, []);

	const processQueue = useCallback(async () => {
		if (!isOnline || isProcessingRef.current) {
			await refreshPendingCount();
			return;
		}

		isProcessingRef.current = true;
		setIsSyncing(true);
		setLastSyncError(null);

		try {
			const pendingSales = await getAllPending();

			for (const pendingSale of pendingSales) {
				await markInFlight(pendingSale.id);

				try {
					await apiClient.post("/sales", pendingSale.sale);
					await markSynced(pendingSale.id);
				} catch (error) {
					const message = getErrorMessage(error);
					const status = getErrorStatus(error);

					if (status === 409) {
						await markSynced(pendingSale.id);
					} else if (status === 400) {
						await markError(pendingSale.id, message);
						setLastSyncError(message);
					} else if (status === 500 || isNetworkError(error)) {
						await markPending(pendingSale.id);
					} else {
						await markPending(pendingSale.id);
						setLastSyncError(message);
					}
				}

				await refreshPendingCount();
			}
		} finally {
			isProcessingRef.current = false;
			setIsSyncing(false);
			await refreshPendingCount();
		}
	}, [isOnline, refreshPendingCount]);

	const enqueueAndTrySync = useCallback(
		async (sale: CreateSaleRequest) => {
			await enqueue(sale);
			await refreshPendingCount();

			if (isOnline) {
				await processQueue();
			}
		},
		[isOnline, processQueue, refreshPendingCount],
	);

	useEffect(() => {
		void refreshPendingCount();
	}, [refreshPendingCount]);

	useEffect(() => {
		if (!isOnline) {
			return;
		}

		void processQueue();
	}, [isOnline, processQueue]);

	useEffect(() => {
		if (!isOnline || pendingCount === 0) {
			return;
		}

		const intervalId = window.setInterval(() => {
			void processQueue();
		}, 2000);

		return () => window.clearInterval(intervalId);
	}, [isOnline, pendingCount, processQueue]);

	return {
		pendingCount,
		isSyncing,
		lastSyncError,
		enqueueAndTrySync,
		processQueue,
	};
}
