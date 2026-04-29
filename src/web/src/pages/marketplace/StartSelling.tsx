import { Package, Store, Users } from 'lucide-react';
import { Link } from 'react-router-dom';

export function StartSelling() {
  const benefits = [
    {
      icon: <Package className="w-8 h-8 text-primary" />,
      title: 'Gestiona tu inventario',
      description: 'Controla tus productos, precios y stock de manera sencilla y en tiempo real.',
    },
    {
      icon: <Users className="w-8 h-8 text-primary" />,
      title: 'Llega a más clientes',
      description: 'Aumenta tu visibilidad y permite que los clientes de tu zona te encuentren fácilmente.',
    },
    {
      icon: <Store className="w-8 h-8 text-primary" />,
      title: 'Configuración fácil',
      description: 'Crea tu tienda en minutos y empieza a vender sin complicaciones técnicas.',
    },
  ];

  return (
    <div id="page-start-selling" className="min-h-screen bg-surface">
      <section className="bg-gradient-to-b from-primary/10 to-surface py-20 px-4">
        <div className="max-w-4xl mx-auto text-center">
          <h1 className="text-4xl md:text-6xl font-bold text-on-surface mb-6">
            Empieza a vender con nuestra plataforma
          </h1>
          <p className="text-xl text-on-surface-variant mb-10 max-w-2xl mx-auto">
            Únete a nuestro marketplace y lleva tu negocio al siguiente nivel. 
            Digitaliza tus ventas y conecta con más clientes hoy mismo.
          </p>
          <Link
            to="/marketplace/create-store"
            className="inline-flex items-center justify-center px-8 py-4 text-lg font-medium rounded-xl bg-primary text-on-primary hover:bg-primary-container active:scale-[0.98] transition-all duration-200 shadow-lg hover:shadow-xl"
          >
            Crear mi tienda
          </Link>
        </div>
      </section>

      <section className="py-16 px-4 max-w-6xl mx-auto">
        <div className="grid grid-cols-1 md:grid-cols-3 gap-8">
          {benefits.map((benefit) => (
            <div 
              key={benefit.title}
              className="bg-surface-container p-8 rounded-2xl text-center hover:bg-surface-container-high transition-colors"
            >
              <div className="inline-flex items-center justify-center w-16 h-16 rounded-full bg-primary/10 mb-6">
                {benefit.icon}
              </div>
              <h3 className="text-xl font-bold text-on-surface mb-4">
                {benefit.title}
              </h3>
              <p className="text-on-surface-variant">
                {benefit.description}
              </p>
            </div>
          ))}
        </div>
      </section>

      <footer className="py-8 px-4 border-t border-surface-container mt-12">
        <div className="max-w-6xl mx-auto text-center">
          <p className="text-sm text-on-surface-variant">© 2024 ArggonStores</p>
        </div>
      </footer>
    </div>
  );
}
