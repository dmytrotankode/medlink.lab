import buildSigningSettings from './signing-settings';
import { batchBase64ToByteArray } from './base64';

class KeySigningService {
  constructor () {
    this.endUser = null;
    this.isInitialized = false;
    if (window.EndUser) {
      this.endUser = new window.EndUser(null, window.EndUserConstants.EndUserLibraryType.SW);
    }
  }

  async initialize () {
    if (this.isInitialized) return;
    if (!this.endUser) throw new Error('Бібліотеку КЕП не завантажено');
    const errorMessage = await this.getErrorMessage();
    if (errorMessage) throw new Error(errorMessage);
    if (await this.endUser.IsInitialized()) return;
    await this.endUser.Initialize(buildSigningSettings());
    this.isInitialized = true;
  }

  getKeyMedias () {
    return this.endUser.GetKeyMedias();
  }

  async getErrorMessage () {
    const libraryInfo = await this.endUser.GetLibraryInfo();
    let errorMessage = '';
    if (!libraryInfo.supported) {
      errorMessage += '<p>Бібліотека web-підпису не підтримується в вашому браузері або ОС</p>';
    }
    if (!libraryInfo.loaded) {
      if (libraryInfo.isNativeLibraryNeedUpdate) {
        errorMessage += `<p>Бібліотека web-підпису потребує оновлення.
                    Будь ласка, встановіть оновлення за посиланням <a target="_blank" href="${libraryInfo.nativeLibraryInstallURL}">Завантажити</a></p>`;
      } else if (libraryInfo.isWebExtensionSupported && !libraryInfo.isWebExtensionInstalled) {
        errorMessage += `<p>Бібліотека web-підпису потребує встановлення web-розширення.
                    Будь ласка, встановіть web-розширення за посиланням <a target="_blank" href="${libraryInfo.webExtensionInstallURL}">Завантажити</a> та оновіть сторінку</p>`;
        errorMessage += `<p>Бібліотека web-підпису потребує встановлення.
                    Будь ласка, встановіть бібліотеку за посиланням <a target="_blank" href="${libraryInfo.nativeLibraryInstallURL}">Завантажити</a> та оновіть сторінку</p>`;
      }
    }
    return errorMessage;
  }

  readPrivateKey (keyMedia, password) {
    const endUserKM = new window.EndUserKeyMedia(keyMedia);
    endUserKM.password = password;
    return this.endUser.ReadPrivateKey(endUserKM);
  }

  signData (dataToSign) {
    const byteArray = typeof dataToSign === 'string' ? new Uint8Array(batchBase64ToByteArray(dataToSign)) : dataToSign;
    return this.endUser.SignDataInternal(true, byteArray, true);
  }
}

let instance = null;

export function keySigningService () {
  if (!instance) instance = new KeySigningService();
  return instance;
}
