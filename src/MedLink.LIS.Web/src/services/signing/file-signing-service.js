import { tr as _tr } from '@/i18n';
import buildSigningSettings from './signing-settings';
import { batchBase64ToByteArray } from './base64';

function logSigning (...args) {
  console.warn('[Signing]', ...args);
}

function formatSigningError (error) {
  if (!error) return { text: 'unknown error' };
  if (typeof error === 'string') return { text: error };
  const message = error.message || (typeof error.GetMessage === 'function' ? error.GetMessage() : '');
  const errorCode = error.errorCode !== undefined ? error.errorCode : (typeof error.GetErrorCode === 'function' ? error.GetErrorCode() : undefined);
  const messageEx = error.messageEx || (typeof error.GetMessageEx === 'function' ? error.GetMessageEx() : '');
  const text = typeof error.toString === 'function' ? error.toString() : String(error);
  return { text, message, errorCode, messageEx };
}

class FileSigningService {
  constructor () {
    this.endUser = null;
    this.isInitialized = false;
    if (window.EndUser) {
      this.endUser = new window.EndUser(null, window.EndUserConstants.EndUserLibraryType.JS);
    }
  }

  async initialize () {
    if (this.isInitialized) return;
    if (!this.endUser) throw new Error(_tr('Бібліотеку КЕП не завантажено'));
    try {
      const alreadyInitialized = await this.endUser.IsInitialized();
      if (alreadyInitialized) {
        this.isInitialized = true;
        return;
      }
      await this.endUser.Initialize(buildSigningSettings());
      this.isInitialized = true;
      this.endUser.SetRuntimeParameter(window.EndUserConstants.EU_SIGN_TYPE_PARAMETER, window.EndUserConstants.EU_SIGN_TYPE_CADES_X_LONG);
    } catch (error) {
      logSigning('initialize failed', formatSigningError(error));
      throw error;
    }
  }

  async loadCertificateData (certificateFiles) {
    if (!certificateFiles || !certificateFiles.length) return undefined;
    const sortedFiles = [...certificateFiles].sort((left, right) => {
      const leftIsKep = /-KEP\.(cer|crt)$/i.test(left.name);
      const rightIsKep = /-KEP\.(cer|crt)$/i.test(right.name);
      if (leftIsKep === rightIsKep) return left.name.localeCompare(right.name);
      return leftIsKep ? -1 : 1;
    });
    const certificates = [];
    for (const certificateFile of sortedFiles) {
      const { data } = await this.readFile(certificateFile);
      certificates.push(data);
    }
    return certificates;
  }

  async readPrivateKey (keyFile, password, certificateFiles = []) {
    try {
      await this.endUser.ResetPrivateKey();
      const certificates = await this.loadCertificateData(certificateFiles);
      const { data, file } = await this.readFile(keyFile);
      const fileName = file.name.toLowerCase();
      if (fileName.endsWith('.jks')) {
        const jksKeys = await this.endUser.GetJKSPrivateKeys(data);
        return await this.endUser.ReadPrivateKeyBinary(jksKeys[0].privateKey, password, certificates);
      }
      if (fileName.endsWith('.pfx') || fileName.endsWith('.p12')) {
        return await this.endUser.ReadPrivateKeyBinary(data, password);
      }
      return await this.endUser.ReadPrivateKeyBinary(data, password, certificates);
    } catch (error) {
      logSigning('readPrivateKey failed', { keyFileName: keyFile && keyFile.name, ...formatSigningError(error) });
      throw error;
    }
  }

  readFile (file) {
    return new Promise((resolve, reject) => {
      const reader = new FileReader();
      reader.onloadend = evt => {
        if (evt.target.readyState !== FileReader.DONE) return;
        resolve({ file, data: new Uint8Array(evt.target.result) });
      };
      reader.onerror = error => reject(error);
      reader.readAsArrayBuffer(file);
    });
  }

  normalizeDataToSign (dataToSign) {
    if (typeof dataToSign === 'string') return new Uint8Array(batchBase64ToByteArray(dataToSign));
    if (Array.isArray(dataToSign)) return new Uint8Array(dataToSign);
    if (dataToSign instanceof ArrayBuffer) return new Uint8Array(dataToSign);
    if (dataToSign instanceof Uint8Array) return dataToSign;
    throw new Error(_tr('Невідомий формат даних для підпису'));
  }

  async signData (dataToSign) {
    return this.endUser.SignDataInternal(true, this.normalizeDataToSign(dataToSign), true);
  }
}

let instance = null;

export function fileSigningService () {
  if (!instance) instance = new FileSigningService();
  return instance;
}
