import { httpRoot } from './http';

const root = '/api/global-admin';

export function listOrganizations () {
  return httpRoot.get(`${root}/organizations`).then(response => response.data);
}

export function getOrganizationPackage (organizationId) {
  return httpRoot.get(`${root}/organizations/${organizationId}/package`).then(response => response.data);
}

export function createOrganization (organizationId, body) {
  return httpRoot.post(`${root}/organizations`, Object.assign({ organizationId }, body || {})).then(response => response.data);
}

export function archiveOrganization (organizationId) {
  return httpRoot.delete(`${root}/organizations/${organizationId}`).then(response => response.data);
}

export function listEmployees (organizationId) {
  return httpRoot.get(`${root}/organizations/${organizationId}/employees`).then(response => response.data);
}

export function createEmployee (organizationId, body) {
  return httpRoot.post(`${root}/organizations/${organizationId}/employees`, body).then(response => response.data);
}

export function saveOrganizationMis (organizationId, baseUrl) {
  return httpRoot.put(`${root}/organizations/${organizationId}/mis`, { baseUrl }).then(response => response.data);
}
