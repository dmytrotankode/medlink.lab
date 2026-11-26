import { API_BASE } from '../http';

function buildSigningSettings () {
  return {
    language: 'uk',
    encoding: 'utf-8',
    httpProxyServiceURL: API_BASE + '/digital-signature',
    directAccess: true,
    CAs: '/statics/data/CAs.json',
    CACertificates: '/statics/data/CACertificates.p7b'
  };
}

export default buildSigningSettings;
