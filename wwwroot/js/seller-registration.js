(() => {
  document.querySelectorAll('[data-registration-documents]').forEach(section => {
    const capacity = section.querySelector('[data-applicant-capacity]');
    const license = section.querySelector('[data-requires-license]');
    const authorizationFile = section.querySelector('[data-authorization-file]');
    const licenseFile = section.querySelector('[data-license-file]');
    function update() {
      authorizationFile.required = capacity.value === 'representative';
      licenseFile.required = license.checked;
      section.querySelector('[data-authorization-label]').textContent = authorizationFile.required ? '*' : '(optional for owners)';
      section.querySelector('[data-license-label]').textContent = licenseFile.required ? '*' : '(optional if not required)';
    }
    capacity.addEventListener('change', update);
    license.addEventListener('change', update);
    update();
    section.querySelectorAll('input[type=file]').forEach(input => input.addEventListener('change', () => {
      input.setCustomValidity(input.files[0]?.size > 5 * 1024 * 1024 ? 'Each document must be 5 MB or smaller.' : '');
      input.reportValidity();
    }));
  });
})();
