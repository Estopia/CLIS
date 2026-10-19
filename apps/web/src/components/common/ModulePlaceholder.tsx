import { routes, type ModuleId } from '@/lib/config/routes';

export function ModulePlaceholder({ moduleId }: { moduleId: ModuleId }) {
  const route = routes.find((module) => module.id === moduleId);
  if (!route) throw new Error('Unrecognised module.');

  return (
    <>
      <h1>{route.title}</h1>
      <p className="page-description">{route.description}</p>
      <section className="placeholder" aria-labelledby="module-status">
        <h2 id="module-status">Not implemented yet</h2>
        <p>
          This module is a development placeholder. No records are loaded and no laboratory
          operations are available.
        </p>
      </section>
    </>
  );
}
