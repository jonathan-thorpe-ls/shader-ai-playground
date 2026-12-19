/*
 * linkb~ : candidate B of Link Phase 2 (Docs/Link/Done/Phase2-AbletonLive.md §5.3, spike S6).
 *
 * Live's transport, as Max for Live's plugsync~ reports it, stamped where it is read. The device
 * (make_device.py) polls plugsync~ with `metro 1`, which runs on Max's scheduler, kept in the
 * audio interrupt in Max for Live, and sends this object the list
 *
 *   <state> <beats, 1 PPQ> <tempo> <sample count>
 *
 * (plugsync~'s tempo outlet gives beats a minute in Live 11.3, not samples a beat as its
 * reference says.)
 *
 * The object stamps it with mach_absolute_time (the clock of Rust's Instant on macOS) and puts it
 * in a ring of one producer and one consumer; a thread of the object empties the ring to UDP,
 * 127.0.0.1:9884. Nothing in the list method or the perform routine allocates, locks or calls the
 * system. One packet a list, 64 bytes, little-endian:
 *
 *   f64 stamp (s), f64 ticks (480 a beat), f64 tempo (bpm), i32 state, i32 signal vector size,
 *   f64 sample rate, u32 sequence, f64 host sample count, f64 seconds since the current signal
 *   vector began, i32 1 when on the main thread
 *
 * The signal inlet is there only so that the perform routine marks the start of each vector.
 *
 * Found on the way (Design §18): Max's global transport ("internal") stays at 0 in Max for Live
 * while Live plays, and itm_getfromarg with no name crashes Live (a null symbol).
 */
#include "ext.h"
#include "ext_obex.h"
#include "z_dsp.h"

#include <arpa/inet.h>
#include <mach/mach_time.h>
#include <netinet/in.h>
#include <pthread.h>
#include <stdatomic.h>
#include <string.h>
#include <sys/socket.h>
#include <unistd.h>

#define RING 1024
#define PORT 9884
#define SIZE 64

typedef struct {
	double t, ticks, tempo;
	int32_t state, vs;
	double sr;
	uint32_t seq;
	double samples, since;
	int32_t main;
} t_pair;

typedef struct _linkb {
	t_pxobject ob;
	double sr;
	long vs;
	double to_seconds;
	_Atomic double vector_t;
	t_pair ring[RING];
	_Atomic uint32_t head, tail;
	uint32_t seq;
	_Atomic int running;
	pthread_t thread;
	int sock;
	struct sockaddr_in to;
} t_linkb;

static t_class *linkb_class;

static double now(t_linkb *x) { return (double)mach_absolute_time() * x->to_seconds; }

static void *sender(void *arg)
{
	t_linkb *x = (t_linkb *)arg;
	unsigned char b[SIZE];
	while (atomic_load(&x->running)) {
		uint32_t tail = atomic_load_explicit(&x->tail, memory_order_relaxed);
		uint32_t head = atomic_load_explicit(&x->head, memory_order_acquire);
		while (tail != head) {
			t_pair *p = &x->ring[tail % RING];
			memcpy(b, &p->t, 8);
			memcpy(b + 8, &p->ticks, 8);
			memcpy(b + 16, &p->tempo, 8);
			memcpy(b + 24, &p->state, 4);
			memcpy(b + 28, &p->vs, 4);
			memcpy(b + 32, &p->sr, 8);
			memcpy(b + 40, &p->seq, 4);
			memcpy(b + 44, &p->samples, 8);
			memcpy(b + 52, &p->since, 8);
			memcpy(b + 60, &p->main, 4);
			sendto(x->sock, b, SIZE, 0, (struct sockaddr *)&x->to, sizeof x->to);
			tail++;
		}
		atomic_store_explicit(&x->tail, tail, memory_order_release);
		usleep(500);
	}
	return NULL;
}

static void linkb_list(t_linkb *x, t_symbol *s, long argc, t_atom *argv)
{
	double t = now(x);
	if (argc < 4)
		return;
	uint32_t head = atomic_load_explicit(&x->head, memory_order_relaxed);
	uint32_t tail = atomic_load_explicit(&x->tail, memory_order_acquire);
	if (head - tail >= RING)
		return;
	t_pair *p = &x->ring[head % RING];
	p->t = t;
	p->state = (int32_t)atom_getlong(argv);
	p->ticks = atom_getfloat(argv + 1) * 480.0;
	p->tempo = atom_getfloat(argv + 2);
	p->vs = (int32_t)x->vs;
	p->sr = x->sr;
	p->seq = x->seq++;
	p->samples = atom_getfloat(argv + 3);
	p->since = t - atomic_load_explicit(&x->vector_t, memory_order_relaxed);
	p->main = pthread_main_np();
	atomic_store_explicit(&x->head, head + 1, memory_order_release);
}

static void linkb_perform64(t_linkb *x, t_object *dsp64, double **ins, long numins, double **outs, long numouts,
	long sampleframes, long flags, void *userparam)
{
	atomic_store_explicit(&x->vector_t, now(x), memory_order_relaxed);
}

static void linkb_dsp64(t_linkb *x, t_object *dsp64, short *count, double samplerate, long maxvectorsize, long flags)
{
	x->sr = samplerate;
	x->vs = maxvectorsize;
	object_method(dsp64, gensym("dsp_add64"), x, linkb_perform64, 0, NULL);
}

static void *linkb_new(t_symbol *s, long argc, t_atom *argv)
{
	t_linkb *x = (t_linkb *)object_alloc(linkb_class);
	if (!x)
		return NULL;
	dsp_setup((t_pxobject *)x, 1);
	mach_timebase_info_data_t tb;
	mach_timebase_info(&tb);
	x->to_seconds = (double)tb.numer / (double)tb.denom / 1e9;
	x->sr = sys_getsr();
	x->vs = sys_getblksize();
	atomic_store(&x->vector_t, now(x));
	atomic_store(&x->head, 0);
	atomic_store(&x->tail, 0);
	x->seq = 0;
	x->sock = socket(AF_INET, SOCK_DGRAM, 0);
	memset(&x->to, 0, sizeof x->to);
	x->to.sin_family = AF_INET;
	x->to.sin_port = htons(PORT);
	x->to.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
	atomic_store(&x->running, 1);
	pthread_create(&x->thread, NULL, sender, x);
	post("linkb~: sending transport pairs to 127.0.0.1:%d", PORT);
	return x;
}

static void linkb_free(t_linkb *x)
{
	dsp_free((t_pxobject *)x);
	atomic_store(&x->running, 0);
	pthread_join(x->thread, NULL);
	close(x->sock);
}

void ext_main(void *r)
{
	t_class *c = class_new("linkb~", (method)linkb_new, (method)linkb_free, sizeof(t_linkb), NULL, A_GIMME, 0);
	class_addmethod(c, (method)linkb_dsp64, "dsp64", A_CANT, 0);
	class_addmethod(c, (method)linkb_list, "list", A_GIMME, 0);
	class_dspinit(c);
	class_register(CLASS_BOX, c);
	linkb_class = c;
}
