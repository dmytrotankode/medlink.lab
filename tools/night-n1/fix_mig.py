import glob, io, re, sys
files = [f for f in glob.glob(r'C:\__MEDLINK___\LABA_N1\src\MedLink.LIS.Api\Migrations\*_0057_n1_verification_critical.cs') if not f.endswith('.Designer.cs')]
if not files: print('NO MIGRATION'); sys.exit(1)
p = files[0]
s = io.open(p, encoding='utf-8').read()
defaults = {
    'autoverify_mode': '"PRECHECK"', 'verify_abnormal_in_group': '"CONFIRM"', 'verify_manual_in_group': '"CONFIRM"',
    'verify_clean_orders_bulk': 'true', 'verify_self_policy': '"ALLOW_MARKED"', 'verify_own_correction': '"ALLOW_MARKED"',
    'critical_notify_mode': '"AFTER_WITHIN_N"', 'critical_methods': '"PHONE,IN_PERSON,MIS,LIS,OTHER"',
    'critical_readback_required': 'true', 'critical_require_doctor_comment': 'true', 'method': '"PHONE"',
}
n = 0
def fix(m):
    global n
    block = m.group(0)
    name = re.search(r'name: "([a-z_]+)"', block).group(1)
    if name in defaults:
        new = re.sub(r'defaultValue: (""|false)', 'defaultValue: ' + defaults[name], block)
        if new != block: n += 1
        return new
    return block
s = re.sub(r'migrationBuilder\.AddColumn<[^>]+>\([^;]*?\);', fix, s, flags=re.S)
io.open(p, 'w', encoding='utf-8', newline='').write(s)
print('FIXED DEFAULTS', n)
