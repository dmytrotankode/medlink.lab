import { fileSigningService } from './file-signing-service';
import { keySigningService } from './key-signing-service';
import { batchBase64ToByteArray } from './base64';
import { BATCH_SIGN_METHOD } from './batch-sign-methods';

export function packageBytes (pkg) {
  return new TextEncoder().encode(JSON.stringify(pkg));
}

export function signBatchData ({ method, dataToSign, frame }) {
  switch (method) {
    case BATCH_SIGN_METHOD.FILE:
      return fileSigningService().signData(dataToSign);
    case BATCH_SIGN_METHOD.KEY:
      return keySigningService().signData(dataToSign);
    case BATCH_SIGN_METHOD.WIDGET:
    default: {
      const dataArray = typeof dataToSign === 'string' ? new Uint8Array(batchBase64ToByteArray(dataToSign)) : dataToSign;
      return frame.SignData(
        dataArray,
        false,
        true,
        window.FrameEndUser.SignAlgo.DSTU4145WithGOST34311,
        null,
        window.FrameEndUser.SignType.CAdES_X_Long
      );
    }
  }
}

export function signerOf (certificate) {
  const info = certificate || {};
  return {
    drfo: info.subjDRFOCode || null,
    name: info.subjCN || null,
    certSerial: info.serial || null
  };
}
