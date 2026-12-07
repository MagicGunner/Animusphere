/*
 * Animusphere G3 Isolated C ABI v1 Shim
 * Implements docs/tasks/B2/abi.md against self-built OpenBLAS v0.3.30 LP64 + LAPACK 3.12.0 + LAPACKE.
 *
 * Exports ONLY the three frozen B2 C ABI v1 symbols:
 *   - as_g3_abi_v1
 *   - as_g3_query_v1
 *   - as_g3_run_v1
 */

#define AS_G3_BUILDING_DLL 1
#include "as_g3_abi_v1.h"

#include <limits.h>
#include <math.h>
#include <stddef.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>

#include "openblas_config.h"
#include "cblas.h"
#define HAVE_LAPACK_CONFIG_H 1
#include "lapacke.h"

/* Compile-time ABI and LP64 width assertions (no dependency on C `long`). */
#if defined(_MSC_VER)
#  define AS_STATIC_ASSERT(cond, msg) static_assert((cond), msg)
#  define AS_ALIGNOF(t) __alignof(t)
#else
#  define AS_STATIC_ASSERT(cond, msg) _Static_assert((cond), msg)
#  define AS_ALIGNOF(t) _Alignof(t)
#endif

AS_STATIC_ASSERT(sizeof(void *) == 8, "G3 ABI v1 requires 64-bit pointers.");
AS_STATIC_ASSERT(sizeof(double) == 8, "G3 ABI v1 requires IEEE binary64 double.");
AS_STATIC_ASSERT(sizeof(int32_t) == 4, "int32_t must be 4 bytes.");
AS_STATIC_ASSERT(sizeof(uint32_t) == 4, "uint32_t must be 4 bytes.");
AS_STATIC_ASSERT(sizeof(uint64_t) == 8, "uint64_t must be 8 bytes.");
AS_STATIC_ASSERT(sizeof(lapack_int) == 4, "G3 ABI v1 requires LP64 32-bit lapack_int.");
AS_STATIC_ASSERT(sizeof(lapack_logical) == 4, "G3 ABI v1 requires LP64 32-bit lapack_logical.");
AS_STATIC_ASSERT(sizeof(blasint) == 4, "G3 ABI v1 requires LP64 32-bit blasint.");

#if defined(OPENBLAS_USE64BITINT) || defined(LAPACK_ILP64)
#  error "G3 ABI v1 strictly forbids ILP64 / USE64BITINT."
#endif

/* OpenBLAS runtime query declarations (provided by linked OpenBLAS static lib). */
extern char *openblas_get_config(void);
extern int openblas_get_num_threads(void);
extern int openblas_get_parallel(void);

#define AS_G3_ALIGN_BYTES ((uint64_t)64ULL)

static int as_g3_is_little_endian(void) {
    const uint32_t probe = 0x01020304U;
    const uint8_t *bytes = (const uint8_t *)&probe;
    return bytes[0] == 0x04U && bytes[1] == 0x03U && bytes[2] == 0x02U && bytes[3] == 0x01U;
}

static int as_g3_verify_runtime_config(void) {
    if (!as_g3_is_little_endian()) {
        return 0;
    }

    const char *cfg = openblas_get_config();
    if (cfg == NULL || cfg[0] == '\0') {
        return 0;
    }
    if (strstr(cfg, "USE64BITINT") != NULL) {
        return 0;
    }
    if (strstr(cfg, "USE_OPENMP") != NULL) {
        return 0;
    }

    /* Single-threaded / sequential OpenBLAS check (parallel == 0, num_threads == 1). */
    if (openblas_get_parallel() != 0) {
        return 0;
    }
    if (openblas_get_num_threads() != 1) {
        return 0;
    }

    /* Verify exact LAPACK 3.12.0 from the locked OpenBLAS v0.3.30 archive. */
    lapack_int major = 0, minor = 0, patch = 0;
    LAPACK_ilaver(&major, &minor, &patch);
    if (major != 3 || minor != 12 || patch != 0) {
        return 0;
    }

    return 1;
}

static int as_g3_is_aligned(const void *ptr, size_t alignment) {
    if (ptr == NULL || alignment == 0) {
        return 0;
    }
    return (((uintptr_t)ptr) % alignment) == 0;
}

static int as_g3_checked_mul_u64(uint64_t a, uint64_t b, uint64_t *out) {
    if (a != 0 && b > UINT64_MAX / a) {
        return 0;
    }
    *out = a * b;
    return 1;
}

static int as_g3_checked_add_u64(uint64_t a, uint64_t b, uint64_t *out) {
    if (b > UINT64_MAX - a) {
        return 0;
    }
    *out = a + b;
    return 1;
}

static int as_g3_align_up_u64(uint64_t value, uint64_t alignment, uint64_t *out) {
    if (value == 0) {
        *out = 0;
        return 1;
    }
    uint64_t rem = value % alignment;
    if (rem == 0) {
        *out = value;
        return 1;
    }
    return as_g3_checked_add_u64(value, alignment - rem, out);
}

typedef struct {
    uintptr_t start;
    uintptr_t end; /* inclusive end address (start + size - 1) for non-empty ranges */
    int non_empty;
} as_g3_range_t;

static int as_g3_make_range(const void *ptr, uint64_t byte_len, as_g3_range_t *out) {
    if (ptr == NULL) {
        return 0;
    }
    if (byte_len == 0) {
        out->start = (uintptr_t)ptr;
        out->end = (uintptr_t)ptr;
        out->non_empty = 0;
        return 1;
    }
    if (byte_len > (uint64_t)UINTPTR_MAX) {
        return 0;
    }
    uintptr_t s = (uintptr_t)ptr;
    uintptr_t span = (uintptr_t)(byte_len - 1ULL);
    if (s > UINTPTR_MAX - span) {
        return 0;
    }
    out->start = s;
    out->end = s + span;
    out->non_empty = 1;
    return 1;
}

static int as_g3_ranges_overlap(as_g3_range_t a, as_g3_range_t b) {
    if (!a.non_empty || !b.non_empty) {
        return 0;
    }
    return !(a.end < b.start || b.end < a.start);
}

static void *as_g3_aligned_alloc_zero(uint64_t byte_len) {
    if (byte_len == 0) {
        return NULL;
    }
    if (byte_len > (uint64_t)SIZE_MAX) {
        return NULL;
    }
#if defined(_WIN32)
    void *p = _aligned_malloc((size_t)byte_len, (size_t)AS_G3_ALIGN_BYTES);
    if (p != NULL) {
        memset(p, 0, (size_t)byte_len);
    }
    return p;
#else
    void *p = NULL;
    uint64_t aligned_len = 0;
    if (!as_g3_align_up_u64(byte_len, AS_G3_ALIGN_BYTES, &aligned_len) || aligned_len > (uint64_t)SIZE_MAX) {
        return NULL;
    }
    if (posix_memalign(&p, (size_t)AS_G3_ALIGN_BYTES, (size_t)aligned_len) != 0) {
        return NULL;
    }
    if (p != NULL) {
        memset(p, 0, (size_t)byte_len);
    }
    return p;
#endif
}

static void as_g3_aligned_free(void *p) {
    if (p == NULL) {
        return;
    }
#if defined(_WIN32)
    _aligned_free(p);
#else
    free(p);
#endif
}

static void as_g3_min_work_bounds(int32_t op, int32_t n, int64_t *min_lwork, int64_t *min_liwork, int64_t *bwork_len) {
    int64_t nn = (int64_t)n;
    if (op == AS_G3_OP_DSYGVD) {
        *min_lwork = (n == 1) ? 1 : (1 + 6 * nn + 2 * nn * nn);
        *min_liwork = (n == 1) ? 1 : (3 + 5 * nn);
        *bwork_len = 0;
    } else if (op == AS_G3_OP_DGGEVX_N) {
        int64_t a = 10 * nn;
        int64_t b = 2 * nn * nn + 8 * nn + 16;
        *min_lwork = (a > b) ? a : b;
        *min_liwork = nn + 6;
        *bwork_len = nn;
    } else {
        /* op == AS_G3_OP_DGGEV */
        *min_lwork = 8 * nn;
        *min_liwork = 0;
        *bwork_len = 0;
    }
}

static int32_t as_g3_validate_query_sizes(
    int32_t op,
    int32_t n,
    double lwork_raw,
    lapack_int liwork_raw,
    uint64_t work_cap_bytes,
    lapack_int *out_lwork,
    lapack_int *out_liwork,
    lapack_int *out_bwork,
    uint64_t *out_total_bytes)
{
    int64_t min_lwork = 0, min_liwork = 0, bwork_len = 0;
    as_g3_min_work_bounds(op, n, &min_lwork, &min_liwork, &bwork_len);

    if (!isfinite(lwork_raw) || lwork_raw <= 0.0 || floor(lwork_raw) != lwork_raw) {
        return AS_G3_RC_QUERY_ANOMALY;
    }
    if (lwork_raw > (double)INT32_MAX) {
        return AS_G3_RC_QUERY_ANOMALY;
    }
    int64_t lwork_i64 = (int64_t)lwork_raw;
    if (lwork_i64 < min_lwork || lwork_i64 > (int64_t)INT32_MAX) {
        return AS_G3_RC_QUERY_ANOMALY;
    }

    int64_t liwork_i64 = 0;
    if (op == AS_G3_OP_DSYGVD) {
        liwork_i64 = (int64_t)liwork_raw;
        if (liwork_i64 <= 0 || liwork_i64 < min_liwork || liwork_i64 > (int64_t)INT32_MAX) {
            return AS_G3_RC_QUERY_ANOMALY;
        }
    } else {
        liwork_i64 = min_liwork;
    }

    uint64_t w_bytes = 0, iw_bytes = 0, bw_bytes = 0;
    uint64_t w_aligned = 0, iw_aligned = 0, bw_aligned = 0;
    uint64_t sum1 = 0, total = 0;

    if (!as_g3_checked_mul_u64((uint64_t)lwork_i64, sizeof(double), &w_bytes) ||
        !as_g3_checked_mul_u64((uint64_t)liwork_i64, sizeof(lapack_int), &iw_bytes) ||
        !as_g3_checked_mul_u64((uint64_t)bwork_len, sizeof(lapack_logical), &bw_bytes) ||
        !as_g3_align_up_u64(w_bytes, AS_G3_ALIGN_BYTES, &w_aligned) ||
        !as_g3_align_up_u64(iw_bytes, AS_G3_ALIGN_BYTES, &iw_aligned) ||
        !as_g3_align_up_u64(bw_bytes, AS_G3_ALIGN_BYTES, &bw_aligned) ||
        !as_g3_checked_add_u64(w_aligned, iw_aligned, &sum1) ||
        !as_g3_checked_add_u64(sum1, bw_aligned, &total))
    {
        return AS_G3_RC_CAPACITY_OR_BUDGET;
    }

    if (total > work_cap_bytes || total > AS_G3_MAX_WORK_CAP_BYTES) {
        return AS_G3_RC_CAPACITY_OR_BUDGET;
    }

    *out_lwork = (lapack_int)lwork_i64;
    *out_liwork = (lapack_int)liwork_i64;
    *out_bwork = (lapack_int)bwork_len;
    *out_total_bytes = total;
    return AS_G3_RC_OK;
}

/*
 * Performs LAPACKE_*_work workspace query using full-size legal temporary buffers
 * as required by docs/tasks/B2/abi.md.
 */
static int32_t as_g3_perform_query(
    int32_t op,
    int32_t n,
    int32_t ld,
    uint64_t work_cap_bytes,
    lapack_int *out_lwork,
    lapack_int *out_liwork,
    lapack_int *out_bwork,
    uint64_t *out_total_bytes,
    int32_t *info)
{
    uint64_t nn = (uint64_t)n * (uint64_t)n;
    uint64_t mat_bytes = 0, vec_bytes = 0;
    if (!as_g3_checked_mul_u64(nn, sizeof(double), &mat_bytes) ||
        !as_g3_checked_mul_u64((uint64_t)n, sizeof(double), &vec_bytes))
    {
        return AS_G3_RC_CAPACITY_OR_BUDGET;
    }

    double *a_tmp = (double *)as_g3_aligned_alloc_zero(mat_bytes);
    double *b_tmp = (double *)as_g3_aligned_alloc_zero(mat_bytes);
    double *vl_tmp = NULL;
    double *vr_tmp = NULL;
    double *ar_tmp = NULL;
    double *ai_tmp = NULL;
    double *be_tmp = NULL;
    double *ls_tmp = NULL;
    double *rs_tmp = NULL;
    double *re_tmp = NULL;
    double *rv_tmp = NULL;
    lapack_int *iwork_tmp = NULL;
    lapack_logical *bwork_tmp = NULL;

    int alloc_ok = (a_tmp != NULL && b_tmp != NULL);
    if (alloc_ok) {
        ar_tmp = (double *)as_g3_aligned_alloc_zero(vec_bytes);
        alloc_ok = (ar_tmp != NULL);
    }
    if (alloc_ok && (op == AS_G3_OP_DGGEVX_N || op == AS_G3_OP_DGGEV)) {
        vl_tmp = (double *)as_g3_aligned_alloc_zero(mat_bytes);
        vr_tmp = (double *)as_g3_aligned_alloc_zero(mat_bytes);
        ai_tmp = (double *)as_g3_aligned_alloc_zero(vec_bytes);
        be_tmp = (double *)as_g3_aligned_alloc_zero(vec_bytes);
        alloc_ok = (vl_tmp != NULL && vr_tmp != NULL && ai_tmp != NULL && be_tmp != NULL);
    }
    if (alloc_ok && op == AS_G3_OP_DGGEVX_N) {
        ls_tmp = (double *)as_g3_aligned_alloc_zero(vec_bytes);
        rs_tmp = (double *)as_g3_aligned_alloc_zero(vec_bytes);
        re_tmp = (double *)as_g3_aligned_alloc_zero(vec_bytes);
        rv_tmp = (double *)as_g3_aligned_alloc_zero(vec_bytes);
        iwork_tmp = (lapack_int *)as_g3_aligned_alloc_zero(((uint64_t)n + 6ULL) * sizeof(lapack_int));
        bwork_tmp = (lapack_logical *)as_g3_aligned_alloc_zero((uint64_t)n * sizeof(lapack_logical));
        alloc_ok = (ls_tmp != NULL && rs_tmp != NULL && re_tmp != NULL && rv_tmp != NULL &&
                    iwork_tmp != NULL && bwork_tmp != NULL);
    }

    if (!alloc_ok) {
        as_g3_aligned_free(bwork_tmp);
        as_g3_aligned_free(iwork_tmp);
        as_g3_aligned_free(rv_tmp);
        as_g3_aligned_free(re_tmp);
        as_g3_aligned_free(rs_tmp);
        as_g3_aligned_free(ls_tmp);
        as_g3_aligned_free(be_tmp);
        as_g3_aligned_free(ai_tmp);
        as_g3_aligned_free(vr_tmp);
        as_g3_aligned_free(vl_tmp);
        as_g3_aligned_free(ar_tmp);
        as_g3_aligned_free(b_tmp);
        as_g3_aligned_free(a_tmp);
        return AS_G3_RC_ALLOC_FAILED;
    }

    /* Populate B = I so temporary query matrices are benign & well-formed. */
    for (int32_t i = 0; i < n; ++i) {
        b_tmp[(size_t)i + (size_t)i * (size_t)ld] = 1.0;
    }

    double work_q = 0.0;
    lapack_int iwork_q = 0;
    lapack_int qinfo = 0;

    if (op == AS_G3_OP_DSYGVD) {
        qinfo = LAPACKE_dsygvd_work(
            LAPACK_COL_MAJOR, 1, 'V', 'L',
            (lapack_int)n, a_tmp, (lapack_int)ld, b_tmp, (lapack_int)ld,
            ar_tmp, &work_q, -1, &iwork_q, -1);
    } else if (op == AS_G3_OP_DGGEVX_N) {
        lapack_int ilo_q = 0, ihi_q = 0;
        double abnrm_q = 0.0, bbnrm_q = 0.0;
        qinfo = LAPACKE_dggevx_work(
            LAPACK_COL_MAJOR, 'N', 'V', 'V', 'B',
            (lapack_int)n, a_tmp, (lapack_int)ld, b_tmp, (lapack_int)ld,
            ar_tmp, ai_tmp, be_tmp,
            vl_tmp, (lapack_int)ld, vr_tmp, (lapack_int)ld,
            &ilo_q, &ihi_q, ls_tmp, rs_tmp, &abnrm_q, &bbnrm_q, re_tmp, rv_tmp,
            &work_q, -1, iwork_tmp, bwork_tmp);
    } else {
        qinfo = LAPACKE_dggev_work(
            LAPACK_COL_MAJOR, 'V', 'V',
            (lapack_int)n, a_tmp, (lapack_int)ld, b_tmp, (lapack_int)ld,
            ar_tmp, ai_tmp, be_tmp,
            vl_tmp, (lapack_int)ld, vr_tmp, (lapack_int)ld,
            &work_q, -1);
    }

    as_g3_aligned_free(bwork_tmp);
    as_g3_aligned_free(iwork_tmp);
    as_g3_aligned_free(rv_tmp);
    as_g3_aligned_free(re_tmp);
    as_g3_aligned_free(rs_tmp);
    as_g3_aligned_free(ls_tmp);
    as_g3_aligned_free(be_tmp);
    as_g3_aligned_free(ai_tmp);
    as_g3_aligned_free(vr_tmp);
    as_g3_aligned_free(vl_tmp);
    as_g3_aligned_free(ar_tmp);
    as_g3_aligned_free(b_tmp);
    as_g3_aligned_free(a_tmp);

    *info = (int32_t)qinfo;
    if (qinfo != 0) {
        return AS_G3_RC_QUERY_ANOMALY;
    }

    return as_g3_validate_query_sizes(
        op, n, work_q, iwork_q, work_cap_bytes,
        out_lwork, out_liwork, out_bwork, out_total_bytes);
}

AS_G3_API uint32_t AS_G3_CALL as_g3_abi_v1(void) {
    if (!as_g3_verify_runtime_config()) {
        return 0U;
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
    /* Validate pointers BEFORE writing any output. */
    if (!as_g3_is_aligned(work_bytes, AS_ALIGNOF(uint64_t)) ||
        !as_g3_is_aligned(info, AS_ALIGNOF(int32_t)))
    {
        return AS_G3_RC_PARAM;
    }

    as_g3_range_t r_wb, r_info;
    if (!as_g3_make_range(work_bytes, sizeof(uint64_t), &r_wb) ||
        !as_g3_make_range(info, sizeof(int32_t), &r_info) ||
        as_g3_ranges_overlap(r_wb, r_info))
    {
        return AS_G3_RC_PARAM;
    }

    *work_bytes = 0ULL;
    *info = INT32_MIN;

    if (op != AS_G3_OP_DSYGVD && op != AS_G3_OP_DGGEVX_N && op != AS_G3_OP_DGGEV) {
        return AS_G3_RC_PARAM;
    }
    if (n < 1 || n > AS_G3_MAX_ORDER || ld != n) {
        return AS_G3_RC_PARAM;
    }
    if (work_cap_bytes == 0 || work_cap_bytes > AS_G3_MAX_WORK_CAP_BYTES) {
        return AS_G3_RC_CAPACITY_OR_BUDGET;
    }
    if (!as_g3_verify_runtime_config()) {
        return AS_G3_RC_INTERNAL;
    }

    lapack_int lwork = 0, liwork = 0, bwork = 0;
    uint64_t total_bytes = 0;
    int32_t rc = as_g3_perform_query(op, n, ld, work_cap_bytes, &lwork, &liwork, &bwork, &total_bytes, info);
    if (rc != AS_G3_RC_OK) {
        *work_bytes = 0ULL;
        return rc;
    }

    *work_bytes = total_bytes;
    return AS_G3_RC_OK;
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
    /* Step 1: Validate all pointers and natural alignment BEFORE writing any output. */
    if (!as_g3_is_aligned(k, AS_ALIGNOF(double)) ||
        !as_g3_is_aligned(kg, AS_ALIGNOF(double)) ||
        !as_g3_is_aligned(out, AS_ALIGNOF(double)) ||
        !as_g3_is_aligned(ilo, AS_ALIGNOF(int32_t)) ||
        !as_g3_is_aligned(ihi, AS_ALIGNOF(int32_t)) ||
        !as_g3_is_aligned(info, AS_ALIGNOF(int32_t)))
    {
        return AS_G3_RC_PARAM;
    }

    /* Check pointer byte ranges for overflow and pairwise overlap before writing anything. */
    uint64_t k_bytes = 0, kg_bytes = 0, out_bytes = 0;
    if (!as_g3_checked_mul_u64(k_count, sizeof(double), &k_bytes) ||
        !as_g3_checked_mul_u64(kg_count, sizeof(double), &kg_bytes) ||
        !as_g3_checked_mul_u64(out_count, sizeof(double), &out_bytes))
    {
        return AS_G3_RC_CAPACITY_OR_BUDGET;
    }

    as_g3_range_t ranges[6];
    if (!as_g3_make_range(k, k_bytes, &ranges[0]) ||
        !as_g3_make_range(kg, kg_bytes, &ranges[1]) ||
        !as_g3_make_range(out, out_bytes, &ranges[2]) ||
        !as_g3_make_range(ilo, sizeof(int32_t), &ranges[3]) ||
        !as_g3_make_range(ihi, sizeof(int32_t), &ranges[4]) ||
        !as_g3_make_range(info, sizeof(int32_t), &ranges[5]))
    {
        return AS_G3_RC_CAPACITY_OR_BUDGET;
    }

    for (int i = 0; i < 6; ++i) {
        for (int j = i + 1; j < 6; ++j) {
            if (as_g3_ranges_overlap(ranges[i], ranges[j])) {
                return AS_G3_RC_PARAM;
            }
        }
    }

    /* All output pointers are non-null, aligned, and disjoint from all inputs/outputs. */
    *ilo = 0;
    *ihi = 0;
    *info = INT32_MIN;

    /* Step 2: Validate op, n, ld, capacities, budget, and runtime config. */
    if (op != AS_G3_OP_DSYGVD && op != AS_G3_OP_DGGEVX_N && op != AS_G3_OP_DGGEV) {
        return AS_G3_RC_PARAM;
    }
    if (n < 1 || n > AS_G3_MAX_ORDER || ld != n) {
        return AS_G3_RC_PARAM;
    }

    uint64_t nn = (uint64_t)n * (uint64_t)n;
    uint64_t expected_out_count = 2ULL * nn + 7ULL * (uint64_t)n + 2ULL;
    if (k_count != nn || kg_count != nn || out_count != expected_out_count) {
        return AS_G3_RC_CAPACITY_OR_BUDGET;
    }
    if (work_cap_bytes == 0 || work_cap_bytes > AS_G3_MAX_WORK_CAP_BYTES) {
        return AS_G3_RC_CAPACITY_OR_BUDGET;
    }
    if (!as_g3_verify_runtime_config()) {
        return AS_G3_RC_INTERNAL;
    }

    /* Step 3: Scan inputs for non-finite entries; for op == 1 verify strict symmetry. */
    for (uint64_t idx = 0; idx < nn; ++idx) {
        if (!isfinite(k[idx]) || !isfinite(kg[idx])) {
            return AS_G3_RC_NONFINITE_OR_STRUCT;
        }
    }
    if (op == AS_G3_OP_DSYGVD) {
        for (int32_t j = 0; j < n; ++j) {
            for (int32_t i = j + 1; i < n; ++i) {
                double kij = k[(size_t)i + (size_t)j * (size_t)ld];
                double kji = k[(size_t)j + (size_t)i * (size_t)ld];
                double gij = kg[(size_t)i + (size_t)j * (size_t)ld];
                double gji = kg[(size_t)j + (size_t)i * (size_t)ld];
                if (kij != kji || gij != gji) {
                    return AS_G3_RC_NONFINITE_OR_STRUCT;
                }
            }
        }
    }

    /* Step 4: Re-query workspace with caller's work_cap_bytes as upper bound. */
    lapack_int lwork = 0, liwork = 0, bwork_len = 0;
    uint64_t total_work_bytes = 0;
    int32_t qrc = as_g3_perform_query(op, n, ld, work_cap_bytes, &lwork, &liwork, &bwork_len, &total_work_bytes, info);
    if (qrc != AS_G3_RC_OK) {
        return qrc;
    }

    /* Step 5: Allocate private copies, temporary output staging buffer, and workspaces. */
    double *a_copy = (double *)as_g3_aligned_alloc_zero(k_bytes);
    double *b_copy = (double *)as_g3_aligned_alloc_zero(kg_bytes);
    double *out_tmp = (double *)as_g3_aligned_alloc_zero(out_bytes);
    double *work = (double *)as_g3_aligned_alloc_zero((uint64_t)lwork * sizeof(double));
    lapack_int *iwork = (liwork > 0) ? (lapack_int *)as_g3_aligned_alloc_zero((uint64_t)liwork * sizeof(lapack_int)) : NULL;
    lapack_logical *bwork = (bwork_len > 0) ? (lapack_logical *)as_g3_aligned_alloc_zero((uint64_t)bwork_len * sizeof(lapack_logical)) : NULL;
    double *w_mu = (op == AS_G3_OP_DSYGVD) ? (double *)as_g3_aligned_alloc_zero((uint64_t)n * sizeof(double)) : NULL;

    if (a_copy == NULL || b_copy == NULL || out_tmp == NULL || work == NULL ||
        (liwork > 0 && iwork == NULL) || (bwork_len > 0 && bwork == NULL) ||
        (op == AS_G3_OP_DSYGVD && w_mu == NULL))
    {
        as_g3_aligned_free(w_mu);
        as_g3_aligned_free(bwork);
        as_g3_aligned_free(iwork);
        as_g3_aligned_free(work);
        as_g3_aligned_free(out_tmp);
        as_g3_aligned_free(b_copy);
        as_g3_aligned_free(a_copy);
        *info = INT32_MIN;
        return AS_G3_RC_ALLOC_FAILED;
    }

    /* Partition staged output buffer per docs/tasks/B2/abi.md. */
    size_t sn = (size_t)n;
    size_t snn = (size_t)nn;
    double *alpha_r = out_tmp;
    double *alpha_i = out_tmp + sn;
    double *beta    = out_tmp + 2 * sn;
    double *lscale  = out_tmp + 3 * sn;
    double *rscale  = out_tmp + 4 * sn;
    double *rconde  = out_tmp + 5 * sn;
    double *rcondv  = out_tmp + 6 * sn;
    double *abnrm   = out_tmp + 7 * sn;
    double *bbnrm   = out_tmp + 7 * sn + 1;
    double *vl      = out_tmp + 7 * sn + 2;
    double *vr      = out_tmp + 7 * sn + 2 + snn;

    lapack_int lapack_info = 0;
    lapack_int ilo_val = 0;
    lapack_int ihi_val = 0;

    if (op == AS_G3_OP_DSYGVD) {
        /* op 1: A = Kg, B = K; ITYPE=1, JOBZ='V', UPLO='L' => Kg * x = mu * K * x. */
        memcpy(a_copy, kg, (size_t)kg_bytes);
        memcpy(b_copy, k, (size_t)k_bytes);

        lapack_info = LAPACKE_dsygvd_work(
            LAPACK_COL_MAJOR, 1, 'V', 'L',
            (lapack_int)n, a_copy, (lapack_int)ld, b_copy, (lapack_int)ld,
            w_mu, work, lwork, iwork, liwork);

        if (lapack_info == 0) {
            for (size_t i = 0; i < sn; ++i) {
                alpha_r[i] = 1.0;
                alpha_i[i] = 0.0;
                beta[i] = w_mu[i];
            }
            /* VL, lscale, rscale, rconde, rcondv, abnrm, bbnrm remain zeroed. */
            memcpy(vr, a_copy, (size_t)k_bytes);
            ilo_val = 0;
            ihi_val = 0;
        }
    } else if (op == AS_G3_OP_DGGEVX_N) {
        /* op 2: A = K, B = Kg; BALANC='N', JOBVL='V', JOBVR='V', SENSE='B'. */
        memcpy(a_copy, k, (size_t)k_bytes);
        memcpy(b_copy, kg, (size_t)kg_bytes);

        lapack_info = LAPACKE_dggevx_work(
            LAPACK_COL_MAJOR, 'N', 'V', 'V', 'B',
            (lapack_int)n, a_copy, (lapack_int)ld, b_copy, (lapack_int)ld,
            alpha_r, alpha_i, beta,
            vl, (lapack_int)ld, vr, (lapack_int)ld,
            &ilo_val, &ihi_val, lscale, rscale, abnrm, bbnrm, rconde, rcondv,
            work, lwork, iwork, bwork);
    } else {
        /* op 3: A = K, B = Kg; JOBVL='V', JOBVR='V'. */
        memcpy(a_copy, k, (size_t)k_bytes);
        memcpy(b_copy, kg, (size_t)kg_bytes);

        lapack_info = LAPACKE_dggev_work(
            LAPACK_COL_MAJOR, 'V', 'V',
            (lapack_int)n, a_copy, (lapack_int)ld, b_copy, (lapack_int)ld,
            alpha_r, alpha_i, beta,
            vl, (lapack_int)ld, vr, (lapack_int)ld,
            work, lwork);

        ilo_val = 0;
        ihi_val = 0;
    }

    *info = (int32_t)lapack_info;

    int32_t rc = AS_G3_RC_OK;
    if (lapack_info != 0) {
        /* Discard staged output on any failure; caller's `out` remains untouched. */
        *ilo = 0;
        *ihi = 0;
        rc = AS_G3_RC_LAPACK_NONZERO;
    } else {
        memcpy(out, out_tmp, (size_t)out_bytes);
        *ilo = (int32_t)ilo_val;
        *ihi = (int32_t)ihi_val;
        rc = AS_G3_RC_OK;
    }

    as_g3_aligned_free(w_mu);
    as_g3_aligned_free(bwork);
    as_g3_aligned_free(iwork);
    as_g3_aligned_free(work);
    as_g3_aligned_free(out_tmp);
    as_g3_aligned_free(b_copy);
    as_g3_aligned_free(a_copy);

    return rc;
}
