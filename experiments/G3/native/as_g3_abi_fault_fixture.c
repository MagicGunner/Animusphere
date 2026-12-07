/*
 * Test-only fault-injection fixture for Animusphere G3 ABI & Worker Isolation tests.
 * NEVER packaged or loaded as a valid solver backend.
 * Controlled solely via environment variable AS_G3_FAULT_MODE inside isolated test workers.
 */

#define AS_G3_BUILDING_DLL 1
#include "as_g3_abi_v1.h"

#include <limits.h>
#include <math.h>
#include <stdlib.h>
#include <string.h>

#if defined(_WIN32)
#  include <windows.h>
#else
#  include <unistd.h>
#endif

static int read_fault_mode(void) {
    const char *v = getenv("AS_G3_FAULT_MODE");
    if (v == NULL || v[0] == '\0') {
        return 0;
    }
    return atoi(v);
}

static int32_t validate_query_value(int32_t op, int32_t n, double lwork_raw, int32_t liwork_raw, uint64_t work_cap_bytes, uint64_t *total_bytes) {
    int64_t nn = (int64_t)n;
    int64_t min_lwork = (op == 1) ? ((n == 1) ? 1 : (1 + 6 * nn + 2 * nn * nn))
                      : (op == 2) ? ((10 * nn > 2 * nn * nn + 8 * nn + 16) ? 10 * nn : (2 * nn * nn + 8 * nn + 16))
                                  : (8 * nn);
    int64_t min_liwork = (op == 1) ? ((n == 1) ? 1 : (3 + 5 * nn))
                       : (op == 2) ? (nn + 6) : 0;
    int64_t bwork_len = (op == 2) ? nn : 0;

    if (!isfinite(lwork_raw) || lwork_raw <= 0.0 || floor(lwork_raw) != lwork_raw || lwork_raw > (double)INT32_MAX) {
        return AS_G3_RC_QUERY_ANOMALY;
    }
    int64_t lwork_i64 = (int64_t)lwork_raw;
    if (lwork_i64 < min_lwork || lwork_i64 > (int64_t)INT32_MAX) {
        return AS_G3_RC_QUERY_ANOMALY;
    }
    int64_t liwork_i64 = (op == 1) ? (int64_t)liwork_raw : min_liwork;
    if (op == 1 && (liwork_i64 < min_liwork || liwork_i64 > (int64_t)INT32_MAX)) {
        return AS_G3_RC_QUERY_ANOMALY;
    }

    uint64_t bytes = ((uint64_t)lwork_i64 * 8ULL + 63ULL) & ~63ULL;
    bytes += ((uint64_t)liwork_i64 * 4ULL + 63ULL) & ~63ULL;
    bytes += ((uint64_t)bwork_len * 4ULL + 63ULL) & ~63ULL;
    if (bytes > work_cap_bytes || bytes > AS_G3_MAX_WORK_CAP_BYTES) {
        return AS_G3_RC_CAPACITY_OR_BUDGET;
    }
    *total_bytes = bytes;
    return AS_G3_RC_OK;
}

AS_G3_API uint32_t AS_G3_CALL as_g3_abi_v1(void) {
    int mode = read_fault_mode();
    if (mode == 1) {
        return 0x00020000U; /* Wrong ABI version */
    }
    if (mode == 2) {
        return 0U; /* Simulated ILP64 / runtime config failure */
    }
    return AS_G3_ABI_VERSION_V1;
}

AS_G3_API int32_t AS_G3_CALL as_g3_query_v1(
    int32_t op,
    int32_t n,
    int32_t ld,
    uint64_t work_cap_bytes,
    uint64_t *work_bytes,
    int32_t *info)
{
    if (work_bytes == NULL || info == NULL) {
        return AS_G3_RC_PARAM;
    }
    *work_bytes = 0ULL;
    *info = INT32_MIN;
    int mode = read_fault_mode();
    if (mode == 2) {
        return AS_G3_RC_INTERNAL;
    }
    if (mode == 10) { /* NaN query */
        *info = 0;
        return validate_query_value(op, n, strtod("NAN", NULL), 100, work_cap_bytes, work_bytes);
    }
    if (mode == 11) { /* +Inf query */
        *info = 0;
        return validate_query_value(op, n, HUGE_VAL, 100, work_cap_bytes, work_bytes);
    }
    if (mode == 12) { /* Non-integer query */
        *info = 0;
        return validate_query_value(op, n, 100.5, 100, work_cap_bytes, work_bytes);
    }
    if (mode == 13) { /* Below lower bound query */
        *info = 0;
        return validate_query_value(op, n, 1.0, 1, work_cap_bytes, work_bytes);
    }
    if (mode == 14) { /* Exceeds INT32_MAX query */
        *info = 0;
        return validate_query_value(op, n, 3000000000.0, 100, work_cap_bytes, work_bytes);
    }
    if (mode == 15) { /* Negative LAPACKE query info */
        *info = -4;
        return AS_G3_RC_QUERY_ANOMALY;
    }

    (void)ld;
    *info = 0;
    uint64_t total = 0;
    int32_t rc = validate_query_value(op, n, (double)(2 * n * n + 8 * n + 16), 3 + 5 * n, work_cap_bytes, &total);
    if (rc == AS_G3_RC_OK) {
        *work_bytes = total;
    }
    return rc;
}

AS_G3_API int32_t AS_G3_CALL as_g3_run_v1(
    int32_t op,
    int32_t n,
    int32_t ld,
    const double *k,
    uint64_t k_count,
    const double *kg,
    uint64_t kg_count,
    uint64_t work_cap_bytes,
    double *out,
    uint64_t out_count,
    int32_t *ilo,
    int32_t *ihi,
    int32_t *info)
{
    (void)op; (void)n; (void)ld; (void)k; (void)k_count; (void)kg; (void)kg_count;
    (void)work_cap_bytes; (void)out; (void)out_count;
    if (ilo == NULL || ihi == NULL || info == NULL) {
        return AS_G3_RC_PARAM;
    }
    *ilo = 0;
    *ihi = 0;
    *info = INT32_MIN;

    int mode = read_fault_mode();
    if (mode == 2) {
        return AS_G3_RC_INTERNAL;
    }
    if (mode == 20) { /* Positive LAPACK INFO */
        *info = 3;
        return AS_G3_RC_LAPACK_NONZERO;
    }
    if (mode == 21) { /* Negative LAPACK INFO */
        *info = -7;
        return AS_G3_RC_LAPACK_NONZERO;
    }
    if (mode == 22) { /* Unknown return code */
        *info = 0;
        return 99;
    }
    if (mode == 30) { /* Simulated native crash inside worker */
#if defined(_WIN32)
        RaiseException(0xC0000005U, EXCEPTION_NONCONTINUABLE, 0, NULL);
#else
        abort();
#endif
        return AS_G3_RC_INTERNAL;
    }
    if (mode == 31) { /* Simulated slow native call (5 s) for in-flight cancel test */
#if defined(_WIN32)
        Sleep(5000);
#else
        sleep(5);
#endif
        *info = 0;
        return AS_G3_RC_OK;
    }
    return AS_G3_RC_INTERNAL;
}
