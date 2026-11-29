# LIS eHealth checks

Read this file only when the parent prompt says `ESOZ: yes`.

Stay inside MedLink LIS on `http://localhost:8085` and `http://localhost:5055`. Do not open the MIS, `mis-test`, or an evomis profile. Do not use MIS eHealth accounts. Do not type those passwords.

Check the screen and the API behavior named in `ROUTE` and `LABEL`. A local mock (`ehealth-proxy.mock` or another host already in this repo's Development settings) may be called. If the screen would send a patient document to production eHealth, stop with `STATUS: BLOCKED` and say so. Do not sign that document.

Do not print tokens or patient names in the report.
