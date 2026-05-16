// MercadoPago Payment Brick JS Interop for Blazor WASM
// This module handles the JS interop between Blazor and the MercadoPago SDK

(function (global) {
  'use strict';

  var mp = {
    sdkLoaded: false,
    brickController: null,
    dotNetRef: null,
    callbacks: {}
  };

  // Set DotNet reference and callback method names from Blazor
  // dotNetRef: DotNetObjectReference to the component
  // onReadyMethod: string name of the Blazor method to call on ready
  // onSubmitMethod: string name of the Blazor method to call on submit
  // onErrorMethod: string name of the Blazor method to call on error
  mp.setCallbacks = function(dotNetRef, onReadyMethod, onSubmitMethod, onErrorMethod) {
    mp.dotNetRef = dotNetRef;
    mp.callbacks = {
      onReady: onReadyMethod,
      onSubmit: onSubmitMethod,
      onError: onErrorMethod
    };
  };

  // Load MercadoPago SDK script dynamically
  mp.loadSdk = function () {
    return new Promise(function (resolve, reject) {
      if (window.mercadopago) {
        mp.sdkLoaded = true;
        resolve();
        return;
      }

      var script = document.createElement('script');
      script.src = 'https://sdk.mercadopago.com/js/v2';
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
  mp.init = async function (containerId, publicKey, preferenceId, amount) {
    try {
      await mp.loadSdk();

      var mpInstance = window.mercadopago;
      // Preload identification types for faster brick
      mpInstance.getIdentificationTypes();

      var self = mp;
      mp.brickController = await mpInstance.bricks().create('payment', containerId, {
        initialization: {
          preferenceId: preferenceId,
          amount: amount
        },
        customization: {
          paymentMethods: {
            creditCard: 'all',
            debitCard: 'all'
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
              // Store resolve for later call from Blazor
              mp._submitResolve = resolve;
            });
          },
          onError: function(error) {
            if (mp.dotNetRef && mp.callbacks.onError) {
              mp.dotNetRef.invokeMethodAsync(mp.callbacks.onError, error.message || String(error));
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