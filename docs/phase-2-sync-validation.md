# Fase 2: acceso y sincronización

Actualización del 9 de diciembre de 2026: se creó y probó un proyecto Supabase independiente. Pasaron la sincronización real entre dos SQLite, restricciones RLS y el recorrido Android de activación, descarga y creación de un cliente ficticio. Se corrigió la serialización de `local_id` null en detalles. Solo la app Android separada de pruebas quedó activa. Ver [entorno y evidencia](supabase-test-environment.md). Continúan pendientes concurrencia simultánea y dos dispositivos físicos; producción no se modificó. Las notas siguientes describen la preparación anterior.

Revisión del 7 de diciembre de 2026. Estado: trabajo local; no validada contra Supabase ni dos teléfonos.

Se reutilizan las 212 pruebas de negocio de fase 1, que incluyen HTTP simulado, paginación, reintentos, protección de cambios pendientes, tombstones y compatibilidad de cuentas por pagar. Son pruebas del cliente, no de RLS ni de concurrencia PostgreSQL.

## Correcciones preparadas

- El esquema permitía a cualquier cuenta autenticada insertar su propia fila en `usuarios` y satisfacer después `tali_authenticated_private_access`. El alta requiere ahora una membresía previa; el administrador debe provisionar el primer acceso. Esto no cambia filas existentes.
- `anon` tenía SELECT sobre toda la tabla de productos, incluido el coste. Se limita a las columnas públicas del catálogo.
- Los scripts antiguos de la web ya no sustituyen la política de líneas por una comprobación de negocio insuficiente: comprueban también solicitud y producto permitidos mediante el helper del esquema base.
- Migración para instalaciones existentes: `docs/db/access-hardening.sql`, después del esquema base. No se ejecutó contra el negocio real.

## Verificación requerida en un entorno de pruebas

1. Crear dos identidades Auth y provisionar únicamente a una como miembro del negocio de pruebas.
2. Comprobar que la cuenta no provisionada no puede autoconcederse membresía ni leer clientes, movimientos o pedidos.
3. Confirmar que anon puede leer el catálogo público, pero no costes ni datos personales.
4. Ejecutar la sincronización desde dos instalaciones aisladas: crear, editar, cancelar, perder la red y reintentar. Verificar UUID, saldos y duplicados en servidor.
5. Ejecutar la prueba de concurrencia y RLS descrita en `accounts-payable-rollout.md` con dos conexiones PostgreSQL.

No se encontró `psql`, Docker ni CLI Supabase disponible en PATH, ni una conexión de pruebas indicada por el usuario. No se certifica el SQL por inspección de texto. Falta ejecutar las migraciones y las pruebas con roles reales antes de cerrar la fase.

Recuperación: estos cambios no eliminan datos. Ante una incompatibilidad, mantener la web en Demo y corregir o detener la publicación; no reabrir la autoasignación de miembros ni la lectura de costes como solución. Conservar un respaldo del esquema y políticas existentes antes de aplicar en pruebas o producción.
