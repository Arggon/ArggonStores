// MercadoPago Payment Brick JS Interop for Blazor WASM
// This module handles the JS interop between Blazor and the MercadoPago SDK.
//
// PCI DSS 4.0 6.4.3 / 11.6.1 (see ArggonManager/docs/security/payment-page-scripts.md):
// - The only authorized third-party script URL is PINNED_SDK_URL below.
// - loadSdk never accepts a caller-supplied URL; only the pin is used.
// - SRI is not feasible: MP serves a floating /js/v2 bundle (no immutable
//   content-addressed URL; bytes can change without a version bump). Integrity
//   relies on CSP script-src allowlisting https://sdk.mercadopago.com plus this
//   pin. Do not add integrity= unless MP publishes a stable hash for a pinned URL.

(function (global) {
  'use strict';

  // Exact authorized SDK URL (PCI 6.4.3 pin). Change only with a Security review
  // and an update to docs/security/payment-page-scripts.md in the same PR.
  var PINNED_SDK_URL = 'https://sdk.mercadopago.com/js/v2';

  var mp = {
    sdkLoaded: false,
    brickController: null,
    dotNetRef: null,
    callbacks: {},
    pinnedSdkUrl: PINNED_SDK_URL
  };

  mp.isAuthorizedSdkUrl = function (url) {
    return typeof url === 'string' && url === PINNED_SDK_URL;
  };

  // Set DotNet reference and callback method names from Blazor
  // dotNetRef: DotNetObjectReference to the component
  // onReadyMethod: string name of the Blazor method to call on ready
  // onSubmitMethod: string name of the Blazor method to call on submit
  // onErrorMethod: string name of the Blazor method to call on error
  // onBinChangeMethod: string name of the Blazor method to call on bin change
  mp.setCallbacks = function(dotNetRef, onReadyMethod, onSubmitMethod, onErrorMethod, onBinChangeMethod) {
    mp.dotNetRef = dotNetRef;
    mp.callbacks = {
      onReady: onReadyMethod,
      onSubmit: onSubmitMethod,
      onError: onErrorMethod,
      onBinChange: onBinChangeMethod
    };
  };

  // Load MercadoPago SDK script dynamically (only when Brick init runs).
  mp.loadSdk = function () {
    return new Promise(function (resolve, reject) {
      if (window.MercadoPago) {
        mp.sdkLoaded = true;
        resolve();
        return;
      }

      if (!mp.isAuthorizedSdkUrl(PINNED_SDK_URL)) {
        reject(new Error('Refused unauthorized MercadoPago SDK URL'));
        return;
      }

      var script = document.createElement('script');
      script.src = PINNED_SDK_URL;
      // crossorigin prepares for a future SRI pin if MP publishes one; without
      // integrity= it does not change the classic script load behavior.
      script.crossOrigin = 'anonymous';
      script.onload = function () {
        mp.sdkLoaded = true;
        resolve();
      };
      script.onerror = function () {
        reject(new Error('Failed to load MercadoPago SDK'));
      };
      document.head.appendChild(script);
    });
  };

  // Initialize with public key and mount brick
  // maxInstallments: max cuotas to show (default 12)
  // payerEmail: optional payer email to prefill
  mp.init = async function (containerId, publicKey, amount, maxInstallments, payerEmail) {
    try {
      await mp.loadSdk();

      if (typeof window.MercadoPago !== 'function') {
        return { success: false, error: 'MercadoPago SDK no disponible' };
      }

      var mpInstance = new window.MercadoPago(publicKey, { locale: 'es-AR' });

      var initialization = {
        amount: amount
      };

      if (payerEmail) {
        initialization.payer = { email: payerEmail };
      }

      mp.brickController = await mpInstance.bricks().create('cardPayment', containerId, {
        initialization: initialization,
        customization: {
          visual: {
            style: { theme: 'bootstrap' }
          },
          paymentMethods: {
            maxInstallments: maxInstallments || 12,
            minInstallments: 1,
            types: {
              included: ['credit_card', 'debit_card']
            }
          }
        },
        callbacks: {
          onReady: function() {
            if (mp.dotNetRef && mp.callbacks.onReady) {
              mp.dotNetRef.invokeMethodAsync(mp.callbacks.onReady);
            }
          },
          onSubmit: function(formData) {
            if (mp.dotNetRef && mp.callbacks.onSubmit) {
              mp.dotNetRef.invokeMethodAsync(mp.callbacks.onSubmit, formData.paymentMethodId || 'card', formData);
            }
            return new Promise(function(resolve) {
              mp._submitResolve = resolve;
            });
          },
          onError: function(error) {
            if (mp.dotNetRef && mp.callbacks.onError) {
              mp.dotNetRef.invokeMethodAsync(mp.callbacks.onError, error.message || String(error));
            }
          },
          onBinChange: function(bin) {
            if (mp.dotNetRef && mp.callbacks.onBinChange) {
              mp.dotNetRef.invokeMethodAsync(mp.callbacks.onBinChange, bin || '');
            }
          }
        }
      });

      return { success: true };
    } catch (error) {
      return { success: false, error: error.message || String(error) };
    }
  };

  // Resolve submit promise (called from Blazor after processing)
  mp.resolveSubmit = function(success) {
    if (mp._submitResolve) {
      mp._submitResolve(success);
      mp._submitResolve = null;
    }
  };

  // Update amount
  mp.updateAmount = function(newAmount) {
    if (mp.brickController && mp.brickController.update) {
      mp.brickController.update({ amount: newAmount });
      return { success: true };
    }
    return { success: false, error: 'Brick not ready' };
  };

  // Cleanup
  mp.unmount = function() {
    if (mp.brickController && mp.brickController.unmount) {
      mp.brickController.unmount();
      mp.brickController = null;
    }
  };

  global.MercadoPagoInterop = mp;

})(window);
