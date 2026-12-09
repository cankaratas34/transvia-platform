// /docs/api: Swagger UI (wwwroot/lib/swagger-ui, yerel kopya) ve kod örneği sekmeleri.
(function () {
  'use strict';
  const el = document.getElementById('swagger-ui');
  if (el && window.SwaggerUIBundle) {
    window.SwaggerUIBundle({
      url: el.dataset.spec,
      dom_id: '#swagger-ui',
      deepLinking: true,
      docExpansion: 'list',
      defaultModelsExpandDepth: 0,
      persistAuthorization: false,
      tryItOutEnabled: false
    });
  } else if (el) {
    el.textContent = 'Etkileşimli başvuru yüklenemedi. OpenAPI belgesini doğrudan açabilirsiniz.';
  }
  document.querySelectorAll('[data-tabs]').forEach(box => {
    const tabs = [...box.querySelectorAll('[role=tab]')];
    tabs.forEach(t => t.addEventListener('click', () => {
      tabs.forEach(x => {
        const on = x === t;
        x.setAttribute('aria-selected', on ? 'true' : 'false');
        document.getElementById(x.getAttribute('aria-controls')).hidden = !on;
      });
    }));
  });
})();
