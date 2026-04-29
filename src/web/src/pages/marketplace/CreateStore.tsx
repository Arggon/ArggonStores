import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import {
  ApiError,
  publicApiClient,
  type RegisterStoreRequest,
  type RegisterStoreResponse,
} from '../../services/api';

type CreateStoreDto = Omit<RegisterStoreRequest, 'ownerUsername' | 'ownerPassword'> & {
  ownerUsername?: string;
  ownerPassword?: string;
};

export function CreateStore() {
  const navigate = useNavigate();
  const [formData, setFormData] = useState<CreateStoreDto>({
    name: '',
    subdomain: '',
    address: '',
    phone: '',
    email: '',
    hours: '',
    ownerUsername: '',
    ownerPassword: '',
  });
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [successMessage, setSuccessMessage] = useState('');

  const getFriendlyErrorMessage = (error: unknown) => {
    if (error instanceof ApiError) {
      if (error.status === 409 || /subdomain/i.test(error.message)) {
        return 'El subdominio ya está en uso';
      }
      if (error.status === 400) {
        return 'Revisa los datos e intenta de nuevo.';
      }
    }

    return 'Error inesperado. Por favor, intenta de nuevo.';
  };

  const createStoreMutation = useMutation({
    mutationFn: (data: CreateStoreDto) => publicApiClient.registerStore(data as RegisterStoreRequest),
    onSuccess: (_response: RegisterStoreResponse) => {
      setSuccessMessage('¡Tienda creada exitosamente! Redirigiendo al login...');
      setTimeout(() => {
        navigate('/login');
      }, 3000);
    },
    onError: (error: unknown) => {
      const message = getFriendlyErrorMessage(error);
      if (error instanceof ApiError && (error.status === 409 || /subdomain/i.test(error.message))) {
        setErrors((prev) => ({ ...prev, subdomain: message }));
        return;
      }

      setErrors((prev) => ({ ...prev, submit: message }));
    },
  });

  const validatePassword = (password: string) => {
    const minLength = 8;
    const hasUpper = /[A-Z]/.test(password);
    const hasNumber = /[0-9]/.test(password);
    const hasSpecial = /[!@#$%^&*(),.?":{}|<>]/.test(password);

    if (password.length < minLength) return 'La contraseña debe tener al menos 8 caracteres';
    if (!hasUpper) return 'La contraseña debe contener al menos una letra mayúscula';
    if (!hasNumber) return 'La contraseña debe contener al menos un número';
    if (!hasSpecial) return 'La contraseña debe contener al menos un carácter especial';
    return null;
  };

  const validateSubdomain = (subdomain: string) => {
    const regex = /^[a-z0-9-]+$/;
    if (!regex.test(subdomain)) {
      return 'El subdominio solo puede contener letras minúsculas, números y guiones';
    }
    return null;
  };

  const handleChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    const { name, value } = e.target;
    setFormData((prev) => ({ ...prev, [name]: value }));
    
    if (errors[name]) {
      setErrors((prev) => {
        const newErrors = { ...prev };
        delete newErrors[name];
        return newErrors;
      });
    }
  };

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    setErrors({});
    setSuccessMessage('');
    const newErrors: Record<string, string> = {};

    if (!formData.name) newErrors.name = 'El nombre de la tienda es requerido';
    if (!formData.subdomain) newErrors.subdomain = 'El subdominio es requerido';
    else {
      const subdomainError = validateSubdomain(formData.subdomain);
      if (subdomainError) newErrors.subdomain = subdomainError;
    }
    if (!formData.address) newErrors.address = 'La dirección es requerida';
    if (!formData.ownerUsername) newErrors.ownerUsername = 'El nombre de usuario es requerido';
    if (!formData.ownerPassword) newErrors.ownerPassword = 'La contraseña es requerida';
    else {
      const passwordError = validatePassword(formData.ownerPassword);
      if (passwordError) newErrors.ownerPassword = passwordError;
    }

    if (Object.keys(newErrors).length > 0) {
      setErrors(newErrors);
      return;
    }

    createStoreMutation.mutate(formData);
  };

  return (
    <div id="page-create-store" className="min-h-screen bg-surface py-12 px-4 sm:px-6 lg:px-8">
      <div className="max-w-2xl mx-auto bg-white rounded-lg shadow-sm border border-gray-200 overflow-hidden">
        <div className="px-6 py-8">
          <div className="text-center mb-8">
            <h1 className="text-3xl font-bold text-on-surface">Registrar Nueva Tienda</h1>
            <p className="text-on-surface-variant mt-2">
              Únete a ArggonStores y comienza a vender hoy mismo
            </p>
          </div>

          {successMessage ? (
            <div className="bg-green-50 border border-green-200 text-green-800 rounded-lg p-4 text-center">
              <span className="material-symbols-outlined text-4xl mb-2">check_circle</span>
              <p className="font-medium">{successMessage}</p>
            </div>
          ) : (
            <form onSubmit={handleSubmit} className="space-y-6">
              {errors.submit && (
                <div className="bg-red-50 border border-red-200 text-red-800 rounded-lg p-4 text-sm">
                  {errors.submit}
                </div>
              )}

              <div className="space-y-4">
                <h2 className="text-xl font-semibold text-on-surface border-b pb-2">
                  Información de la Tienda
                </h2>
                
                <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                  <div>
                    <label htmlFor="name" className="block text-sm font-medium text-on-surface mb-1">
                      Nombre de la Tienda *
                    </label>
                    <input
                      id="name"
                      type="text"
                      name="name"
                      value={formData.name}
                      onChange={handleChange}
                      className={`w-full px-3 py-2 border rounded-md focus:outline-none focus:ring-2 focus:ring-primary ${
                        errors.name ? 'border-red-500' : 'border-gray-300'
                      }`}
                      placeholder="Mi Tienda"
                    />
                    {errors.name && <p className="text-red-500 text-xs mt-1">{errors.name}</p>}
                  </div>

                  <div>
                    <label htmlFor="subdomain" className="block text-sm font-medium text-on-surface mb-1">
                      Subdominio *
                    </label>
                    <div className="flex items-center">
                      <input
                        id="subdomain"
                        type="text"
                        name="subdomain"
                        value={formData.subdomain}
                        onChange={handleChange}
                        className={`w-full px-3 py-2 border rounded-l-md focus:outline-none focus:ring-2 focus:ring-primary ${
                          errors.subdomain ? 'border-red-500' : 'border-gray-300'
                        }`}
                        placeholder="mi-tienda"
                      />
                      <span className="px-3 py-2 bg-gray-100 border border-l-0 border-gray-300 rounded-r-md text-gray-500 text-sm">
                        .arggonstores.com
                      </span>
                    </div>
                    {errors.subdomain && <p className="text-red-500 text-xs mt-1">{errors.subdomain}</p>}
                  </div>
                </div>

                <div>
                  <label htmlFor="address" className="block text-sm font-medium text-on-surface mb-1">
                    Dirección *
                  </label>
                  <input
                    id="address"
                    type="text"
                    name="address"
                    value={formData.address}
                    onChange={handleChange}
                    className={`w-full px-3 py-2 border rounded-md focus:outline-none focus:ring-2 focus:ring-primary ${
                      errors.address ? 'border-red-500' : 'border-gray-300'
                    }`}
                    placeholder="123 Calle Principal"
                  />
                  {errors.address && <p className="text-red-500 text-xs mt-1">{errors.address}</p>}
                </div>

                <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                  <div>
                    <label htmlFor="phone" className="block text-sm font-medium text-on-surface mb-1">
                      Teléfono
                    </label>
                    <input
                      id="phone"
                      type="tel"
                      name="phone"
                      value={formData.phone}
                      onChange={handleChange}
                      className="w-full px-3 py-2 border border-gray-300 rounded-md focus:outline-none focus:ring-2 focus:ring-primary"
                      placeholder="+1234567890"
                    />
                  </div>

                  <div>
                    <label htmlFor="email" className="block text-sm font-medium text-on-surface mb-1">
                      Correo Electrónico
                    </label>
                    <input
                      id="email"
                      type="email"
                      name="email"
                      value={formData.email}
                      onChange={handleChange}
                      className="w-full px-3 py-2 border border-gray-300 rounded-md focus:outline-none focus:ring-2 focus:ring-primary"
                      placeholder="contacto@mitienda.com"
                    />
                  </div>
                </div>

                <div>
                  <label htmlFor="hours" className="block text-sm font-medium text-on-surface mb-1">
                    Horario de Atención
                  </label>
                  <input
                    id="hours"
                    type="text"
                    name="hours"
                    value={formData.hours}
                    onChange={handleChange}
                    className="w-full px-3 py-2 border border-gray-300 rounded-md focus:outline-none focus:ring-2 focus:ring-primary"
                    placeholder="Lunes a Viernes, 9:00 AM - 6:00 PM"
                  />
                </div>
              </div>

              <div className="space-y-4 pt-4">
                <h2 className="text-xl font-semibold text-on-surface border-b pb-2">
                  Cuenta de Administrador
                </h2>
                
                <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                  <div>
                    <label htmlFor="ownerUsername" className="block text-sm font-medium text-on-surface mb-1">
                      Nombre de Usuario *
                    </label>
                    <input
                      id="ownerUsername"
                      type="text"
                      name="ownerUsername"
                      value={formData.ownerUsername}
                      onChange={handleChange}
                      className={`w-full px-3 py-2 border rounded-md focus:outline-none focus:ring-2 focus:ring-primary ${
                        errors.ownerUsername ? 'border-red-500' : 'border-gray-300'
                      }`}
                      placeholder="admin"
                    />
                    {errors.ownerUsername && <p className="text-red-500 text-xs mt-1">{errors.ownerUsername}</p>}
                  </div>

                  <div>
                    <label htmlFor="ownerPassword" className="block text-sm font-medium text-on-surface mb-1">
                      Contraseña *
                    </label>
                    <input
                      id="ownerPassword"
                      type="password"
                      name="ownerPassword"
                      value={formData.ownerPassword}
                      onChange={handleChange}
                      className={`w-full px-3 py-2 border rounded-md focus:outline-none focus:ring-2 focus:ring-primary ${
                        errors.ownerPassword ? 'border-red-500' : 'border-gray-300'
                      }`}
                      placeholder="********"
                    />
                    {errors.ownerPassword && <p className="text-red-500 text-xs mt-1">{errors.ownerPassword}</p>}
                    <p className="text-xs text-gray-500 mt-1">
                      Mín. 8 caracteres, 1 mayúscula, 1 número, 1 carácter especial
                    </p>
                  </div>
                </div>
              </div>

              <div className="pt-6 flex items-center justify-end gap-4">
                <button
                  type="button"
                  onClick={() => navigate('/marketplace')}
                  className="px-4 py-2 text-sm font-medium text-on-surface-variant hover:text-on-surface"
                >
                  Cancelar
                </button>
                <button
                  type="submit"
                  disabled={createStoreMutation.isPending}
                  className="px-6 py-2 bg-primary text-white text-sm font-medium rounded-md hover:bg-primary-dark focus:outline-none focus:ring-2 focus:ring-offset-2 focus:ring-primary disabled:opacity-50 disabled:cursor-not-allowed flex items-center gap-2"
                >
                  {createStoreMutation.isPending ? (
                    <>
                      <span className="material-symbols-outlined animate-spin text-sm">sync</span>
                      Creando...
                    </>
                  ) : (
                    'Crear Tienda'
                  )}
                </button>
              </div>
            </form>
          )}
        </div>
      </div>
    </div>
  );
}
